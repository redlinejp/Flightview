using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class NativeStoreDisplay
    {
        private RectTransform pylonLayer;
        private readonly List<Pylon> pylons = new List<Pylon>();
        private readonly List<Icon> pylonIcons = new List<Icon>();

        private static readonly FieldInfo WeaponMountDefinition = AccessTools.Field(typeof(Weapon), "mount");
        private readonly Dictionary<Hardpoint, Vector3> mountPositions = new Dictionary<Hardpoint, Vector3>();
        private bool pylonsDirty;

        private static readonly FieldInfo WeaponHardpoint = AccessTools.Field(typeof(Weapon), "hardpoint");
        private static Color OtherStore { get { return HudTheme.Opacity(Green, .82f); } }
        private static Color SelectedStore { get { return HudTheme.Colors ? HudTheme.Colors.HudUnitSelected : Green; } }

        private sealed class Pylon
        {
            internal Transform Mount;
            internal Vector3 LocalPosition;
            internal WeaponStation Station;
            internal Sprite Glyph;
            internal readonly List<Weapon> Weapons = new List<Weapon>();
        }

        private void LoadoutChanged() { pylonsDirty = true; }

        private void BindPylons(Aircraft plane)
        {
            pylons.Clear();
            if (loadout)
                foreach (var station in plane.weaponStations)
                {
                    if (station == null || station.Cargo || !station.WeaponInfo ||
                        station.WeaponInfo.hideInDisplay) continue;
                    foreach (var weapon in station.Weapons)
                    {
                        if (!weapon) continue;
                        var hardpoint = (Hardpoint)WeaponHardpoint.GetValue(weapon);
                        var mount = hardpoint != null && hardpoint.transform ? hardpoint.transform : weapon.transform;
                        Pylon group = pylons.Find(p => p.Mount == mount && p.Station == station);
                        if (group == null)
                        {
                            Vector3 point;
                            if (hardpoint == null || !mountPositions.TryGetValue(hardpoint, out point))
                                point = plane.transform.InverseTransformPoint(mount.position);
                            var definition = WeaponMountDefinition == null ? null : WeaponMountDefinition.GetValue(weapon) as WeaponMount;
                        var glyph = glyphs.FromStore(station.WeaponInfo, definition ? definition.prefab : null, modelRoot);
                        group = new Pylon { Mount = mount, LocalPosition = point, Station = station, Glyph = glyph };
                            pylons.Add(group);
                        }
                        group.Weapons.Add(weapon);
                    }
                }
            while (pylonIcons.Count < pylons.Count)
            {
                var icon = new Icon(pylonLayer, "Pylon " + (pylonIcons.Count + 1), new Rect(0, 0, 7, 17));
                icon.AddOutline();
                pylonIcons.Add(icon);
            }
            for (int i = pylons.Count; i < pylonIcons.Count; i++) pylonIcons[i].Set(null, 0);
            pylonsDirty = false;
        }

        private static bool HasSingleGun(WeaponStation station)
        {
            int guns = 0;
            foreach (var weapon in station.Weapons)
            {
                if (weapon && weapon is Gun)
                {
                    guns++;
                    if (guns == 2) break;
                }
            }
            return guns == 1;
        }

        private void UpdatePylons(Aircraft plane)
        {
            if (pylonsDirty) BindPylons(plane);
            if (!background || !loadout) { pylonLayer.gameObject.SetActive(false); return; }
            if (!pylonLayer.gameObject.activeSelf) pylonLayer.gameObject.SetActive(true);
            var slot = data.Widgets["airframe"].Rect;
            float scale = AirframeScale();
            var selected = loadout.currentWeaponStation;
            Sprite selectedGlyph = null;
            float leftEdge = aircraftLeft, rightEdge = aircraftRight;
            float leftFill = -1, rightFill = -1, sharedFill = -1;
            for (int i = 0; i < pylons.Count; i++)
            {
                var pylon = pylons[i];
                var icon = pylonIcons[i];
                if (!pylon.Mount) { icon.Set(null, 0); continue; }
                Vector3 point = pylon.LocalPosition - aircraftBounds.center;
                icon.Position(slot.center + new Vector2(point.x, -point.z) * scale);
                bool loaded = false;
                float reload = 0;
                foreach (var weapon in pylon.Weapons)
                {
                    if (!weapon || weapon.GetAmmoTotal() <= 0) continue;
                    if (weapon.GetAmmoLoaded() > 0) { loaded = true; break; }
                    reload = Mathf.Max(reload, weapon.GetReloadProgress());
                }
                float fill = loaded ? 1 : reload;
                bool isSelected = pylon.Station == selected;
                var mounted=pylon.Glyph;
                if (isSelected && !selectedGlyph) selectedGlyph=mounted;
                icon.Set(mounted, fill, isSelected ? SelectedStore : OtherStore, pylon.LocalPosition.x > .05f,glyphs.Interior(mounted));
                icon.IncludePylon(this, ref leftEdge, ref rightEdge);
                if (isSelected)
                {
                    sharedFill = Mathf.Max(sharedFill, fill);
                    float x = pylon.LocalPosition.x;
                    if (x < -.05f) leftFill = Mathf.Max(leftFill, fill);
                    if (x > .05f) rightFill = Mathf.Max(rightFill, fill);
                }
            }
            var info = selected != null ? selected.WeaponInfo : null;
            var sprite = selectedGlyph ? selectedGlyph : glyphs.FromStore(info,null,modelRoot);
            if (sprite && info.gun && HasSingleGun(selected)) sprite = null;
            if (sprite && sharedFill < 0) sharedFill = selected.GetAmmoLoaded() > 0 ? 1 : 0;
            var inside=glyphs.Interior(sprite);
            selectedLeft.Set(sprite, leftFill < 0 ? sharedFill : leftFill, null, false,inside);
            selectedRight.Set(sprite, rightFill < 0 ? sharedFill : rightFill, null, true,inside);
            PositionSideIcons(sprite, leftEdge, rightEdge);
        }
    }
}
