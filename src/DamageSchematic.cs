using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class NativeStoreDisplay
    {
        private static readonly FieldInfo NativeAirframe = AccessTools.Field(typeof(StatusDisplay), "aircraftBackground");
        private static readonly FieldInfo NativePartStatus = AccessTools.Field(typeof(StatusDisplay), "statusDisplays");
        private static readonly FieldInfo LinkedPart = AccessTools.Field(typeof(PartStatusDisplay), "unitPart");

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
    }
}
