using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class NativeStoreDisplay
    {
        private static readonly FieldInfo LiveStatus = AccessTools.Field(typeof(Aircraft), "statusDisplay");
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
        private WeaponManager loadout;
        private Bounds aircraftBounds;
        private GameObject modelRoot;
        private readonly NativeFlightIndicators indicators = new NativeFlightIndicators();
        private float aircraftLeft, aircraftRight;
        private Sprite spacedStore;
        private float spacedLeft, spacedRight;
        private const float SideArtGap = 10f;
        private static Image CreateImage(Transform host, string name)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(host, false);
            image.raycastTarget = false;
            return image;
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
