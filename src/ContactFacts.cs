using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
    // Sensor and unit facts shared by the display and the optional selector.
    internal partial class TargetingProvider
    {
        internal static Unit Selected(Aircraft plane)
        {
            var weapons = plane.weaponManager;
            if (!weapons) return null;
            var list = weapons.GetTargetList();
            return list != null && list.Count > 0 ? list[0] : null;
        }

        internal static bool IsMissileWeapon(WeaponInfo weapon)
        {
            // Nuclear Option also uses Missile for bombs, artillery and unguided rockets.
            return weapon && (weapon.missile || weapon.name == "info_missile_ufo" || weapon.laserGuided);
        }

        internal static bool HasBombGuidance(WeaponInfo info)
        {
            // The cluster dispenser uses the impact sight. Its submunitions select their own contacts.
            if (!info || !info.bomb || info.name == "info_Bomb_cluster1" || !info.weaponPrefab) return false;
            var seeker = info.weaponPrefab.GetComponentInChildren<OpticalSeekerBomb>(true);
            var body = info.weaponPrefab.GetComponent<Missile>();
            return seeker && seeker.enabled && body && body.GetTorque() > 0;
        }

        // A station may have multiple independently aimed weapons. The host's
        // station summary reports only the last item it visited.
        internal static bool StationTargets(WeaponStation station, Aircraft player)
        {
            if (station == null || station.Cargo || station.Ammo <= 0 || !station.WeaponInfo) return false;
            if (station.Turrets != null)
                foreach (var turret in station.Turrets)
                    if (turret && turret.GetTarget() == player) return true;
            if (station.Weapons != null)
                foreach (var weapon in station.Weapons)
                    if (weapon && weapon.GetTarget() == player) return true;
            return false;
        }

        internal static FactionHQ BuildingOwner(Building building)
        {
            if (building.NetworkHQ) return building.NetworkHQ;
            var airbase = building.GetAirbase();
            return airbase ? airbase.CurrentHQ : null;
        }

        internal static WeaponInfo RoundWeapon(Missile round)
        {
            if (!round) return null;
            var info = round.GetWeaponInfo();
            if (info || !round.definition || !round.definition.unitPrefab) return info;
            var prefab = round.definition.unitPrefab.GetComponent<Missile>();
            return prefab ? prefab.GetWeaponInfo() : null;
        }

        internal static bool IsAircraftAirToAir(Missile missile, WeaponInfo weapon)
        {
            if (!missile || !weapon || !IsMissileWeapon(weapon) || weapon.laserGuided) return false;
            Unit launcher = missile.owner;
            if (!launcher && missile.ownerID != PersistentID.None) UnitRegistry.TryGetUnit(missile.ownerID, out launcher);
            if (launcher && !(launcher is Aircraft)) return false;

            // IRM-S1 and similar missiles share air and ground mounts. The launcher
            // distinguishes an aircraft-fired round from a surface-launched SAM.
            var effectiveness = weapon.effectiveness;
            return weapon.name.StartsWith("AAM", StringComparison.OrdinalIgnoreCase) ||
                weapon.name == "info_AIR-2_Genie" || weapon.name == "info_missile_ufo" ||
                (launcher is Aircraft && effectiveness.antiAir > Mathf.Max(effectiveness.antiSurface, effectiveness.antiRadar));
        }

        internal static Vector3 BuildingPoint(Building building)
        {
            var collider = building.GetComponentInChildren<Collider>();
            return collider ? collider.bounds.center : building.transform.position;
        }

        internal static bool TargetingPlayer(Unit unit, Aircraft plane)
        {
            // Nuclear Option 0.34.6 updates this list for both local AI and
            // replicated aircraft. A general threat rating is not a designation.
            var aircraft = unit as Aircraft;
            return aircraft && aircraft.weaponManager && aircraft.weaponManager.CheckIsTarget(plane) &&
                !aircraft.IsLanded();
        }
    }

    internal static class MapContacts
    {
        private static readonly FieldInfo Tracking = AccessTools.Field(typeof(UnitMapIcon), "trackingInfo");

        internal static bool OnScreen(Camera camera, Vector3 position)
        {
            var screen = camera.WorldToScreenPoint(position);
            return screen.z > 0 && camera.pixelRect.Contains(new Vector2(screen.x, screen.y));
        }

        internal static bool Visible(UnitMapIcon icon)
        {
            return icon && icon.unit && !icon.unit.disabled && icon.gameObject.activeSelf &&
                icon.iconImage && icon.iconImage.enabled && icon.iconImage.sprite && icon.iconImage.gameObject.activeSelf;
        }

        internal static bool TryGet(Unit unit, out UnitMapIcon icon)
        {
            icon = null;
            return DynamicMap.i && DynamicMap.i.TryGetIcon(unit, out icon) && Visible(icon);
        }

        internal static FactionHQ Faction(Unit unit)
        {
            var building = unit as Building;
            if (building) return TargetingProvider.BuildingOwner(building);
            if (unit.NetworkHQ) return unit.NetworkHQ;
            var round = unit as Missile;
            return round && round.owner ? round.owner.NetworkHQ : null;
        }

        internal static TrackingInfo Track(UnitMapIcon icon) { return (TrackingInfo)Tracking.GetValue(icon); }

        internal static Vector3 Position(UnitMapIcon icon, TrackingInfo track)
        {
            return track == null ? icon.unit.transform.position : track.GetPosition().ToLocalPosition();
        }
    }
}
