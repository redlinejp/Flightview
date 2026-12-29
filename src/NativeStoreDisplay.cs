using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed class NativeStoreDisplay
    {
        private static readonly FieldInfo LiveStatus = AccessTools.Field(typeof(Aircraft), "statusDisplay");
        private static readonly FieldInfo NativeAirframe = AccessTools.Field(typeof(StatusDisplay), "aircraftBackground");
        private static readonly FieldInfo NativePartStatus = AccessTools.Field(typeof(StatusDisplay), "statusDisplays");
        private static readonly FieldInfo LinkedPart = AccessTools.Field(typeof(PartStatusDisplay), "unitPart");
        private readonly StoreGlyphs glyphs;
        private static Color Green { get { return HudTheme.Ink; } }
        private static Color AirframeInk { get { return Green; } }
        private static Color Empty { get { return HudTheme.Opacity(Green, .43f); } }
        private readonly FlightData data;
        private readonly Transform parent;
        private GameObject root;
        private RectTransform layout,utilityLayout;
        private Icon countermeasureIcon;
        private Icon selectedLeft, selectedRight;
        private RectTransform pylonLayer;
        private readonly List<Pylon> pylons = new List<Pylon>();
        private readonly List<Icon> pylonIcons = new List<Icon>();
        private WeaponManager loadout;
        private Bounds aircraftBounds;
        private GameObject modelRoot;
        private static readonly FieldInfo WeaponMountDefinition = AccessTools.Field(typeof(Weapon), "mount");
        private readonly Dictionary<Hardpoint, Vector3> mountPositions = new Dictionary<Hardpoint, Vector3>();
        private bool pylonsDirty;
        private readonly NativeFlightIndicators indicators = new NativeFlightIndicators();
        private float aircraftLeft, aircraftRight;
        private Sprite spacedStore;
        private float spacedLeft, spacedRight;
        private const float SideArtGap = 10f;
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
        private RectTransform schematic;
        private Image background;
        private Aircraft lastPlane;
        private StatusDisplay liveStatus;
        private readonly List<DamageLayer> parts = new List<DamageLayer>();

        private struct DamageLayer
        {
            internal Image Source, Display;
            internal UnitPart Part;
            internal PartStatusDisplay Native;
            internal bool Schematic;
        }

        private void BindAircraft(Aircraft plane, StatusDisplay status)
        {
            if (schematic)
            {
                schematic.gameObject.SetActive(false);
                Object.Destroy(schematic.gameObject);
            }
            parts.Clear();
            if (loadout) loadout.OnWeaponsLoaded -= LoadoutChanged;
            loadout = plane.weaponManager;
            if (loadout) loadout.OnWeaponsLoaded += LoadoutChanged;
            var airframePrefab = plane.definition.unitPrefab ? plane.definition.unitPrefab.GetComponent<Aircraft>() : null;
            aircraftBounds = FlightviewPlugin.AirframeBounds(airframePrefab ? airframePrefab : plane, plane.definition);
            mountPositions.Clear();
            if (airframePrefab && airframePrefab.weaponManager && loadout)
            {
                var standard = airframePrefab.weaponManager.hardpointSets;
                var equipped = loadout.hardpointSets;
                for (int i = 0; i < Mathf.Min(standard.Length, equipped.Length); i++)
                {
                    var templatePoints = standard[i].hardpoints;
                    var live = equipped[i].hardpoints;
                    for (int j = 0; j < Mathf.Min(templatePoints.Count, live.Count); j++)
                        if (live[j] != null && templatePoints[j] != null && templatePoints[j].transform)
                            mountPositions[live[j]] = airframePrefab.transform.InverseTransformPoint(templatePoints[j].transform.position);
                }
            }
            pylonsDirty = true;
            lastPlane = plane;
            liveStatus = status;
            background = null;
            modelRoot = airframePrefab ? airframePrefab.gameObject : null;
            var source=status ? (Image)NativeAirframe.GetValue(status) : null;
            NativeInk.Bind(source);
            bool useDisplay=source && NativeInk.CanShow(source.sprite);
            var sprite=useDisplay ? source.sprite : glyphs.FromAircraft(modelRoot, plane.definition.jsonKey, ref aircraftBounds);
            spacedStore = null;

            Rect slot = data.Widgets["airframe"].Rect;
            background = CreateImage(layout, "Aircraft");
            schematic = background.rectTransform;
            schematic.anchorMin = schematic.anchorMax = Vector2.up;
            schematic.anchoredPosition = new Vector2(slot.center.x, -slot.center.y);
            Vector2 size = sprite.rect.size;
            float fit = Mathf.Min(slot.width / size.x, slot.height / size.y);
            schematic.sizeDelta = size * fit;
            pylonLayer.SetAsLastSibling();
            background.sprite = sprite;
            if (useDisplay) background.material=source.material;
            background.color = AirframeInk;
            var ink = VisibleBounds(sprite);
            aircraftLeft = slot.center.x + (ink.xMin - .5f) * size.x * fit;
            aircraftRight = slot.center.x + (ink.xMax - .5f) * size.x * fit;
            if (!status) return;

            // Keep the game’s damage subscriptions, thresholds and fade. Align the drawn
            // indicators to the same airframe coordinates as the pylon glyphs.
            var nativeParts = NativePartStatus.GetValue(status) as List<PartStatusDisplay>;
            if (nativeParts == null) return;
            float scale = AirframeScale();
            // Some stock lists repeat an Image with the same damage subscription.
            // Deduplicate by the component, never by sprite or part name: mirror
            // partners can share artwork and must remain individually responsive.
            var shown=new HashSet<Image>();
            foreach (var part in nativeParts)
            {
                if(part==null)continue;
                var image=part.partImage;
                if(!image || !shown.Add(image))continue;
                var unitPart=LinkedPart.GetValue(part) as UnitPart;
                bool native=useDisplay && image.sprite && image.rectTransform.IsChildOf(source.rectTransform);
                if(!native && !unitPart)continue;
                var marker=CreateImage(schematic,"Damage "+image.name);
                marker.rectTransform.anchorMin=marker.rectTransform.anchorMax=new Vector2(.5f,.5f);
                bool exact=native && PlaceDamage(source,image,marker);
                if(exact)
                {
                    marker.sprite=image.sprite;
                    marker.material=image.material;
                    marker.preserveAspect=image.preserveAspect;
                }
                else if(unitPart)
                {
                    Transform center=unitPart.CenterOfMass ? unitPart.CenterOfMass : unitPart.transform;
                    Vector3 local=plane.transform.InverseTransformPoint(center.position)-aircraftBounds.center;
                    marker.sprite=glyphs.Damage;
                    marker.rectTransform.anchoredPosition=new Vector2(local.x,local.z)*scale;
                    marker.rectTransform.sizeDelta=new Vector2(16,16);
                }
                else { Object.Destroy(marker.gameObject); continue; }
                marker.enabled = false;
                parts.Add(new DamageLayer { Source=image, Display=marker, Part=unitPart, Native=part, Schematic=exact });
            }
        }

        private readonly Vector3[] partCorners=new Vector3[4];
        private bool PlaceDamage(Image frame,Image part,Image overlay)
        {
            // Use the background's own local coordinates. Parts may have negative scale,
            // an off-centre pivot, or an extra transformed parent on the airframe.
            var basis=frame.rectTransform;
            if(basis.rect.width<=0 || basis.rect.height<=0)return false;
            part.rectTransform.GetWorldCorners(partCorners);
            Vector2 a=basis.InverseTransformPoint(partCorners[0]);
            Vector2 b=basis.InverseTransformPoint(partCorners[1]);
            Vector2 d=basis.InverseTransformPoint(partCorners[3]);
            DamageView.Pose pose;
            if(!DamageView.Project(basis.rect,schematic.sizeDelta,a,b,d,out pose))return false;
            var draw=overlay.rectTransform;
            draw.anchoredPosition=pose.Center;
            draw.sizeDelta=pose.Size;
            draw.localRotation=Quaternion.Euler(0,0,pose.Angle);
            draw.localScale=new Vector3(1,pose.Flip,1);
            return true;
        }

        private float AirframeScale()
        {
            Vector2 size = schematic.sizeDelta;
            return Mathf.Min(size.x / Mathf.Max(1f, aircraftBounds.size.x),
                size.y / Mathf.Max(1f, aircraftBounds.size.z));
        }

        private static Image CreateImage(Transform host, string name)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(host, false);
            image.raycastTarget = false;
            return image;
        }

        private void UpdateAircraft(Aircraft plane)
        {
            var status = LiveStatus.GetValue(plane) as StatusDisplay;
            if (lastPlane != plane || !ReferenceEquals(status, liveStatus)) BindAircraft(plane, status);
            if (background) background.color = AirframeInk;
            foreach (var layer in parts)
            {
                var src = layer.Source;
                bool detached=layer.Part && layer.Part.IsDetached();
                // The host can retire the Unity part after setting its detached swatch.
                if(src && !layer.Part && src.color.r>.01f && src.color.g<.01f && src.color.b>.01f)detached=true;
                float condition=layer.Native.displayCondition;
                layer.Display.enabled=src && (layer.Schematic || detached || condition<.999f);
                if(layer.Display.enabled){
                    Color ink=DamageView.Section(condition,detached,src.color,AirframeInk,HudTheme.Alert);
                    if(layer.Display.color!=ink)layer.Display.color=ink;
                }
            }
        }

        private sealed class Icon
        {
            internal readonly Image Base, Fill;
            internal Vector2 Size { get { return frame.sizeDelta; } }
            private readonly RectTransform frame;
            private readonly Rect slot;
            private Sprite current;
            private bool miniature;
            private readonly bool noseUp;

            internal Icon(Transform holder, string name, Rect bounds, bool alignWeapon=true)
            {
                noseUp=alignWeapon;
                slot = bounds;
                frame = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
                frame.SetParent(holder, false);
                frame.anchorMin = frame.anchorMax = new Vector2(0, 1);
                frame.anchoredPosition = new Vector2(slot.center.x, -slot.center.y);
                Base = Layer("Outline");
                Fill = Layer("Fill");
                Base.type = Fill.type = Image.Type.Filled;
                frame.gameObject.SetActive(false);
            }

            private Image Layer(string name)
            {
                var img = CreateImage(frame, name);
                var r = img.rectTransform;
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = r.offsetMax = Vector2.zero;
                return img;
            }

            internal void AddOutline()
            {
                miniature = true;
                var outline = Fill.gameObject.AddComponent<Outline>();
                outline.effectDistance = new Vector2(.55f, -.55f);
                // Separate the pylon from the fuselage line it may lie over.
                outline.effectColor = new Color(0f, 0f, 0f, .82f);
            }

            internal void Position(Vector2 point)
            {
                frame.anchoredPosition = new Vector2(point.x, -point.y);
            }

            internal void FitWidth(float limit,Rect ink)
            {
                var size=current.rect.size;
                var bounds=slot.size;
                bounds.x=Mathf.Min(bounds.x,limit);
                if(size.x>size.y) bounds=new Vector2(bounds.y,bounds.x);
                frame.sizeDelta=size*Mathf.Min(bounds.x/Mathf.Max(1,size.x*ink.width),bounds.y/Mathf.Max(1,size.y*ink.height));
            }

            internal void IncludePylon(NativeStoreDisplay display, ref float left, ref float right)
            {
                if (!current || !frame.gameObject.activeSelf) return;
                bool turned = current.rect.width > current.rect.height;
                float width = turned ? frame.rect.height : frame.rect.width;
                float center = frame.anchoredPosition.x;
                const float stroke = .55f;
                if (center - width / 2 - stroke >= left && center + width / 2 + stroke <= right) return;
                Rect ink = display.VisibleBounds(current);
                float min = (turned ? ink.yMin : ink.xMin) - .5f;
                float max = (turned ? ink.yMax : ink.xMax) - .5f;
                bool mirrored = turned ? frame.localScale.y < 0 : frame.localScale.x < 0;
                left = Mathf.Min(left, center + width * (mirrored ? -max : min) - stroke);
                right = Mathf.Max(right, center + width * (mirrored ? -min : max) + stroke);
            }

            internal void Set(Sprite sprite, float amount, Color? tint = null, bool mirror = false, Sprite inside = null)
            {
                bool show = sprite;
                if (frame.gameObject.activeSelf != show) frame.gameObject.SetActive(show);
                if (!show) return;
                if (current != sprite)
                {
                    current = sprite;
                    Base.sprite = sprite;
                    Fill.sprite = inside ? inside : sprite;
                    Base.material=NativeInk.For(sprite);
                    Fill.material=NativeInk.For(Fill.sprite);
                    Vector2 size = Base.sprite.rect.size;
                    bool turn = noseUp && size.x > size.y;
                    Vector2 available = turn ? new Vector2(slot.height, slot.width) : slot.size;
                    frame.sizeDelta = size * Mathf.Min(available.x / size.x, available.y / size.y);
                    frame.localRotation = turn ? Quaternion.Euler(0, 0, -90) : Quaternion.identity;
                    Base.fillMethod = Fill.fillMethod = turn ? Image.FillMethod.Horizontal : Image.FillMethod.Vertical;
                    Fill.fillOrigin = turn ? 1 : 0;
                    Base.fillOrigin = 1 - Fill.fillOrigin;
                }
                // Reflect across the aircraft centerline while keeping the nose up.
                bool turned = noseUp && sprite.rect.width > sprite.rect.height;
                frame.localScale = mirror ? (turned ? new Vector3(1, -1, 1) : new Vector3(-1, 1, 1)) : Vector3.one;
                if(inside)
                {
                    // Preserve the light fill on the large pair. A pylon mark
                    // can be a single screen pixel wide, so its fill carries the ink.
                    Base.enabled=true;
                    Base.fillAmount=1;
                    Base.color=amount>0 ? tint ?? Green : Empty;
                    Fill.color=HudTheme.Opacity(tint ?? Green,miniature ? .94f : .20f);
                    Fill.fillAmount=Mathf.Clamp01(amount);
                    Fill.enabled=amount>0;
                    return;
                }
                Base.fillAmount = 1 - Mathf.Clamp01(amount);
                Base.enabled = amount < 1;
                Base.color = Empty;
                Fill.color = tint ?? Green;
                Fill.fillAmount = Mathf.Clamp01(amount);
                Fill.enabled = amount > 0;
            }
        }

        internal NativeStoreDisplay(FlightData source, Transform host)
        {
            data = source; parent = host; glyphs = new StoreGlyphs();
        }

        private void Create()
        {
            root = new GameObject("Flightview stores", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(parent, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1;
            layout = (RectTransform)new GameObject("HUD coordinates", typeof(RectTransform)).transform;
            layout.SetParent(root.transform, false);
            layout.anchorMin = layout.anchorMax = Vector2.zero;
            layout.pivot = new Vector2(0, 1);
            layout.sizeDelta = new Vector2(1920, 1080);
            utilityLayout=(RectTransform)new GameObject("Propulsion coordinates",typeof(RectTransform)).transform;
            utilityLayout.SetParent(root.transform,false);
            utilityLayout.anchorMin=utilityLayout.anchorMax=Vector2.zero;
            utilityLayout.pivot=Vector2.up;
            utilityLayout.sizeDelta=layout.sizeDelta;
            pylonLayer = (RectTransform)new GameObject("Pylons", typeof(RectTransform)).transform;
            pylonLayer.SetParent(layout, false);
            pylonLayer.anchorMin = pylonLayer.anchorMax = pylonLayer.pivot = Vector2.up;
            pylonLayer.sizeDelta = layout.sizeDelta;
            selectedLeft = CreateSelectedIcon("Left selected store", "leftStore");
            selectedRight = CreateSelectedIcon("Right selected store", "rightStore");
            var cm = data.Widgets["countermeasure"].Rect;
            // A square ECM signal needs the same vertical allowance as the
            // tall flare plate. Use the existing center and a single active icon.
            countermeasureIcon = new Icon(layout, "Active countermeasure",
                new Rect(cm.center.x - cm.height * .5f, cm.y, cm.height, cm.height),false);
        }

        private Rect VisibleBounds(Sprite sprite) { return glyphs.Ink(sprite); }

        private Icon CreateSelectedIcon(string name, string widget)
        {
            Rect slot = data.Widgets[widget].Rect;
            // Broader pod and bomb profiles may use available space at the
            // original centers. FitWidth still enforces the wingtip clearance.
            float width = Mathf.Max(slot.width, 36f);
            return new Icon(pylonLayer, name, new Rect(slot.center.x - width * .5f, slot.y, width, slot.height));
        }

        private void PositionSideIcons(Sprite sprite, float leftEdge, float rightEdge)
        {
            if (!sprite || (spacedStore == sprite && spacedLeft == leftEdge && spacedRight == rightEdge)) return;
            spacedLeft = leftEdge;
            spacedRight = rightEdge;
            var ink = VisibleBounds(sprite);
            var area=data.Widgets["stationPanel"].Rect;
            float available=Mathf.Max(1,Mathf.Min(leftEdge-area.xMin,area.xMax-rightEdge)-SideArtGap-3);
            selectedLeft.FitWidth(available,ink); selectedRight.FitWidth(available,ink);
            var size = selectedLeft.Size;
            bool turned = sprite.rect.width > sprite.rect.height;
            // Bilinear filtering spreads the two visible edges into adjacent screen pixels.
            float inward = (turned ? (ink.yMax - .5f) * size.y : (ink.xMax - .5f) * size.x) + 1f;
            float offsetY=turned ? (ink.center.x-.5f)*size.x : (.5f-ink.center.y)*size.y;
            // Keep the source centers at +/-69 whenever the visible wings and
            // real pylon silhouettes fit. Move both sides out equally if needed.
            var left=data.Widgets["leftStore"].Rect.center;
            var right=data.Widgets["rightStore"].Rect.center;
            float safe=Mathf.Max(0f,Mathf.Max(left.x-leftEdge+SideArtGap+inward,rightEdge+SideArtGap+inward-right.x));
            selectedLeft.Position(new Vector2(left.x-safe,left.y-offsetY));
            selectedRight.Position(new Vector2(right.x+safe,right.y-offsetY));
            spacedStore = sprite;
        }

        internal Sprite AircraftSymbol {get{return background?background.sprite:null;}}
        internal Sprite LeftSymbol {get{return selectedLeft!=null ? selectedLeft.Base.sprite : null;}}
        internal Sprite ActiveDefense {get{return countermeasureIcon!=null?countermeasureIcon.Base.sprite:null;}}
        private void PositionPanel(RectTransform panel,Region id,Rect viewport,float scale)
        {
            var p=data.Layout.Transform(id);
            panel.anchoredPosition=viewport.center+new Vector2(p.Shift.x-960,540-p.Shift.y)*scale;
            float s=p.Scale*scale;
            panel.localScale=new Vector3(s,s,1);
        }

        internal bool Pending;
        internal void Update(Aircraft plane, Camera camera)
        {
            if(Pending){ Hide(); return; }
            if (!root) Create();
            if (!root.activeSelf) root.SetActive(true);
            Rect viewport = camera.pixelRect;
            float scale = Mathf.Min(viewport.width / 1920f, viewport.height / 1080f);
            PositionPanel(layout,Region.Aircraft,viewport,scale);
            PositionPanel(utilityLayout,Region.Power,viewport,scale);
            UpdateAircraft(plane);

            UpdatePylons(plane);
            indicators.Update(plane, utilityLayout, Green, data);
            var cm = plane.countermeasureManager == null ? null : plane.countermeasureManager.GetActiveCountermeasure();
            float available = cm && cm.ammo > 0 ? 1f : 0f;
            if (cm && cm.chargeable)
            {
                var supply = plane.GetPowerSupply();
                if (supply != null) available = Mathf.Clamp01(supply.GetCharge());
            }
            var counter=glyphs.Countermeasure(cm);
            countermeasureIcon.Set(counter, available,null,false,glyphs.Interior(counter));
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

        internal bool FanReading(out float forward,out float reverse)
        {
            return indicators.FanReading(out forward,out reverse);
        }

        internal bool NozzleCaption(out string text, out Vector2 point, out float alpha)
        {
            return indicators.NozzleCaption(utilityLayout, out text, out point, out alpha);
        }

        internal void Hide()
        {
            NativeFlightIndicators.ShowOverlayCaption(null);
            if (root && root.activeSelf) root.SetActive(false);
        }
        internal void Dispose()
        {
            if (loadout) loadout.OnWeaponsLoaded -= LoadoutChanged;
            indicators.Dispose();
            if (root) Object.Destroy(root);
            parts.Clear();
            glyphs.Dispose();
            NativeInk.Release();
        }
    }
}
