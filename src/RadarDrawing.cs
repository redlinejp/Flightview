using System;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private static readonly string[] RadarLayers = { "sectorRails", "rangeRingLarge", "rangeRingMedium", "rangeRingSmall" };

        private int radarMode;
        internal void CycleRadar() { radarMode = (radarMode + 1) % 3; }

        private void DrawRadar(Aircraft plane)
        {
            Rect box = data.Widgets["scope"].Rect;
            Vector2 center = data.Widgets["rangeRingLarge"].Rect.center;
            if (radarMode!=0 && HasChart()) { DrawWideMap(plane,LevelInfo.i.LoadedMapSettings); return; }

            Sprite("solid", box, HudTheme.MapBacking);
            if (plane.radar && plane.radar.activated)
            {
                float height = center.y - box.yMin;
                float left = Mathf.Atan2(center.x - box.xMin, height) * Mathf.Rad2Deg;
                float rightLimit = Mathf.Atan2(box.xMax - center.x, height) * Mathf.Rad2Deg;
                DrawRadarSweep(center, box, Mathf.PingPong(Time.time * 75f, left + rightLimit) - left);
            }

            // Only the unrotated backing lives inside an IMGUI clip group.
            // A rotated matrix inside this group also rotates its origin.
            GUI.BeginGroup(box);
            try
            {
                foreach (string slot in RadarLayers)
                {
                    var layer = data.Widgets[slot];
                    Rect r = layer.Rect;
                    if (layer.Sprite != "sector") r.center = center;
                    r.position -= box.position;
                    Sprite(layer.Sprite, r, Tint(InstrumentInk, layer.Alpha));
                }
            }
            finally { GUI.EndGroup(); }

            var basis = RadarProjection.From(plane.transform);
            var position = plane.transform.position;
            float pixels = box.width * .5f / (ranges.Radar>0?ranges.Radar:DisplayPlan.Radar.Far);
            ScopeHeader(box,plane.radar,plane.radar && plane.radar.activated,pixels);
            foreach (var site in missionTargets.CaptureSites)
            {
                Vector2 point = center + basis.Relative(site.Center.ToLocalPosition() - position) * pixels;
                DrawSite(box,point,25f);
            }
            // In a dense group, keep the selected fix visible without moving it.
            for (int pass=0; pass<2; ++pass)
            foreach (var c in contacts)
            {
                if (c.Designated != (pass==1)) continue;
                Vector2 point = center + basis.Relative(c.LocalPosition - position) * pixels;
                DrawRadarContact(c, box, point, basis.Heading, true);
            }
            DrawMapGlyph("mapOwnship",center,20f*MapSymbolScale(false),0,Green);
            DrawScopeFrame(box);
        }

        private void DrawSite(Rect box, Vector2 point, float diameter)
        {
            float span=diameter*RadarProjection.Fit(box,point,diameter*.5f);
            if (span>0) Center("captureBase",point,span,span,Caution);
        }

        private void DrawScopeFrame(Rect box)
        {
            const float thick = 2f, tab = 15f;
            StrokeRect(box, 1.35f, Tint(InstrumentInk, .46f));
            for (int side = 0; side < 4; side++)
            {
                bool right = side % 2 != 0, bottom = side >= 2;
                float x = right ? box.xMax - thick : box.xMin;
                float y = bottom ? box.yMax - thick : box.yMin;
                Sprite("solid", new Rect(right ? box.xMax - tab : x, y, tab, thick), InstrumentInk);
                Sprite("solid", new Rect(x, bottom ? box.yMax - tab : y, thick, tab), InstrumentInk);
            }
        }

        private void DrawRadarSweep(Vector2 center, Rect box, float angle)
        {
            float radians = angle * Mathf.Deg2Rad;
            float dx = Mathf.Sin(radians);
            float side = dx < 0 ? center.x - box.xMin : box.xMax - center.x;
            float dy = Mathf.Cos(radians);
            // Include the half-width of the rotated strip so its outer corner stops at the frame.
            float radius = Mathf.Min((side - dy) / Mathf.Max(.0001f, Mathf.Abs(dx)),
                (center.y - box.yMin - Mathf.Abs(dx)) / dy);
            var saved = GUI.matrix;
            try
            {
                GUI.matrix = saved * Matrix4x4.TRS(center, Quaternion.Euler(0, 0, angle), Vector3.one);
                GUI.color = Tint(InstrumentInk, .55f);
                GUI.DrawTexture(new Rect(-1, -radius, 2, radius), Texture2D.whiteTexture);
            }
            finally { GUI.matrix = saved; }
        }

        private void DrawWideMap(Aircraft plane, MapSettings map)
        {
            Rect box = data.Widgets["wideMap"].Rect;
            if (!(map.MapSize.x > 0 && map.MapSize.y > 0)) return;
            var pos = plane.GlobalPosition();
            float px = Mathf.Min(box.width / map.MapSize.x, box.height / map.MapSize.y);
            Vector2 mapCenter = box.center;
            if (radarMode == 1)
            {
                // Only the regional map is centered on the player.
                // Never show a smaller rendition than the theater overview.
                px = Mathf.Max(px,box.width*.5f/(ranges.Region>0?ranges.Region:DisplayPlan.Region.Middle));
                mapCenter -= new Vector2(pos.x, -pos.z) * px;
            }
            ScopeHeader(box,plane.radar,plane.radar && plane.radar.activated,px);
            GUI.BeginGroup(box);
            try
            {
                var full = new Rect(0, 0, box.width, box.height);
                var dots = data.Widgets["mapBacking"];
                Sprite(dots.Sprite, full, Tint(HudTheme.Colors ? Color.Lerp(Color.black,HudTheme.Colors.MapBackground,.09f) : Color.black, dots.Alpha));
                var sprite = map.MapImage;
                if (sprite && sprite.texture)
                {
                    var size = map.MapSize * px;
                    Rect terrain = new Rect(mapCenter - box.position - size / 2, size);
                    Rect uv = sprite.rect;
                    uv = new Rect(uv.x / sprite.texture.width, uv.y / sprite.texture.height,
                        uv.width / sprite.texture.width, uv.height / sprite.texture.height);
                    GUI.color = Color.white;
                    GUI.DrawTextureWithTexCoords(terrain, sprite.texture, uv);
                }
                Sprite("gridLines", full, Tint(InstrumentInk, data.Widgets["wideMap"].Alpha));
            }
            finally { GUI.EndGroup(); }

            foreach (var site in missionTargets.CaptureSites)
            {
                var point = mapCenter + new Vector2(site.Center.x, -site.Center.z) * px;
                DrawSite(box,point,36f);
            }
            foreach(var location in missionTargets.Locations)
            {
                var point=mapCenter+new Vector2(location.x,-location.z)*px;
                float diameter=27f*RadarProjection.Fit(box,point,13.5f);
                if(diameter>0)Center("mapObjective",point,diameter,diameter,Caution);
            }
            // In a dense group, keep the selected fix visible without moving it.
            for (int pass=0; pass<2; ++pass)
            foreach (var c in contacts)
            {
                if (c.Designated != (pass==1)) continue;
                var position = c.LocalPosition.ToGlobalPosition();
                var point = mapCenter + new Vector2(position.x, -position.z) * px;
                DrawRadarContact(c, box, point, 0, false);
            }
            var own = mapCenter + new Vector2(pos.x, -pos.z) * px;
            float ownSize = 20f * MapSymbolScale(radarMode==2);
            float angle = RadarProjection.From(plane.transform).Heading;
            ownSize *= RadarProjection.Fit(box,own,RadarProjection.RotatedRadius(ownSize,angle));
            DrawMapGlyph("mapOwnship", own, ownSize, angle, InstrumentInk);
            DrawScopeFrame(box);
        }

        private static Color MapColor(bool friendly, bool hostile, bool selected=false, bool alternate=false, bool objective=false)
        {
            if(alternate && hostile && !friendly) return objective ? Alert : Color.white;
            var theme = HudTheme.Colors;
            if (theme && selected) return friendly ? theme.MapIconFriendlySelected :
                hostile ? theme.MapIconHostileSelected : theme.MapIconNeutralSelected;
            if (theme) return friendly ? theme.MapIconFriendly : hostile ? theme.MapIconHostile : theme.MapIconNeutral;
            return friendly ? Ally : hostile ? Alert : Green;
        }

        private void DrawRadarContact(Contact c, Rect box, Vector2 point, float referenceHeading, bool compact)
        {
            if (!OnScope(c) || !box.Contains(point)) return;
            bool bearing = c.MapBearing.HasValue;
            float angle = bearing ? c.MapBearing.Value-referenceHeading : 0f;
            if (float.IsNaN(angle) || float.IsInfinity(angle)) { bearing=false; angle=0; }

            bool orient=false;
            var native=DisplayPlan.NativeIcons ? ContactSprite(c,bearing,out orient) : null;
            float stockAngle=orient ? angle : 0;

            // Only the radar and the two Flightview maps use these silhouettes.
            // Never infer a heading on an unobserved contact with no history.
            string symbol;
            float size;
            if (c.MissileSymbol && bearing) { symbol=c.AirToAir?"missileChevron":"mapMissile"; size=13f; }
            else if (c.Unit is Aircraft && bearing) { symbol="mapAir"; size=16f; }
            else if (c.Unit is Ship && bearing) { symbol="mapShip"; size=17f; }
            else if (c.Unit is Missile || c.Unit is Aircraft || c.Unit is Ship)
            { symbol="mapUnknown"; size=13f; angle=0; }
            else { symbol="mapSurface"; size=13f; angle=0; }

            float scale = MapSymbolScale(!compact && radarMode==2);
            float radius = RadarProjection.RotatedRadius(size,angle);
            if(native)radius=Mathf.Max(radius,RadarProjection.RotatedRadius(size,stockAngle));
            if (c.ShowTargetLabel || c.Designated) radius=Mathf.Max(radius,14f);
            scale *= RadarProjection.Fit(box,point,radius*scale);
            if (!(scale > 0)) return;
            // An active destroy objective sets the symbol color. A selection
            // keeps its own brackets. Leave incoming warning colors alone.
            bool alternate=DisplayPlan.AlternateEnemyColors && !(c.MissileSymbol && c.Immediate);
            var ink=MapColor(c.Friendly,c.Hostile,c.Designated && !alternate,alternate,c.ShowTargetLabel);
            if (c.ShowTargetLabel) Center("mapObjective",point,27f*scale,27f*scale,ink);
            if (c.Designated) Center("mapSelected",point,28f*scale,28f*scale,MapColor(c.Friendly,c.Hostile,true));
            if(native && DrawNativeSymbol(native,point,size*scale,stockAngle,ink))return;
            DrawMapGlyph(symbol,point,size*scale,angle,ink);
        }

        private float MapSymbolScale(bool full)
        {
            // Let the smallest marks survive the handheld's 2/3 scale.
            float compact=Mathf.Clamp01((1f-canvasScale)*3f);
            return full ? .78f+.20f*compact : 1f+.10f*compact;
        }

        private void DrawMapGlyph(string symbol, Vector2 at, float size, float heading, Color ink)
        {
            if (!(size>0)) return;
            if (Mathf.Abs(heading)<.001f) { Center(symbol,at,size,size,ink); return; }
            // Rotate in the instrument's frame, never inside the terrain clip.
            // A single white coverage texture per type keeps headings continuous.
            var saved=GUI.matrix;
            try
            {
                GUI.matrix=saved*Matrix4x4.TRS(at,Quaternion.Euler(0,0,heading),Vector3.one);
                Center(symbol,Vector2.zero,size,size,ink);
            }
            finally { GUI.matrix=saved; }
        }
    }
}
