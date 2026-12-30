using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private static Color Green { get { return HudTheme.Ink; } }
        private static Color Ally { get { return HudTheme.Friend; } }
        private const float WarningHeadingPoints = 24f;
        private static Color Alert { get { return HudTheme.Alert; } }
        private static Color Caution { get { return HudTheme.Warning; } }
        private readonly FlightData data;
        internal readonly NativeStoreDisplay StoreDisplay;
        private readonly SightCanvas world;
        private Aircraft worldAircraft;
        private Camera worldCamera;
        private int worldFrame = -1, canvasFrame = -1;
        private bool guidedGravityBomb;

        internal FlightHudOverlay(FlightData source, Transform host)
        {
            data = source;
            StoreDisplay = new NativeStoreDisplay(source, host);
            world = new SightCanvas(host);
            Canvas.preWillRenderCanvases += BeforeHudRender;
        }
        internal void Dispose()
        {
            CockpitAlerts.ReleaseBrakes();
            Canvas.preWillRenderCanvases -= BeforeHudRender;
            world.Dispose();
            StoreDisplay.Dispose();
        }

        private float nextSample;
        private GSample gSample;
        private string chaseFuel, chaseThrottle;
        private int chaseThrottlePercent = -1;
        private float fuelFraction;
        private Color fuelColor;
        private string terrainReading, verticalSpeedReading;
        private Pilot gPilot;
        private float currentG, peakG;
        private bool warning;
        private string warningTypeLine;
        private readonly List<string> warningTypes = new List<string>();
        internal bool Visible;

        internal void Reset()
        {
            CockpitAlerts.ReleaseBrakes();
            Visible = false;
            EnemyColors.Restore();
            SetWorldView(null, null);
            // Changing cameras temporarily hides the HUD on the same aircraft.
            StoreDisplay.Hide();
            nextSample = 0;
            contacts.Clear();
        }

        internal static bool SelectedPosition(Aircraft plane, out Vector3 pos)
        {
            Unit target = TargetingProvider.Selected(plane);
            pos = Vector3.zero;
            UnitMapIcon icon;
            if (!target || !MapContacts.TryGet(target, out icon)) return false;
            pos = MapContacts.Position(icon, MapContacts.Track(icon));
            return true;
        }

        internal void SampleG(Aircraft plane)
        {
            var pilot = plane && plane.pilots != null && plane.pilots.Length > 0 ? plane.pilots[0] : null;
            if (pilot != gPilot) peakG = 0;
            gPilot = pilot;
            if (!pilot) return;
            // GIndicators.Refresh projects the pilot's acceleration onto aircraft up.
            currentG = Vector3.Dot(pilot.GetAccel() + Vector3.up, plane.transform.up);
            peakG = Mathf.Max(currentG, peakG);
        }

        internal void Refresh(Aircraft plane, bool showDamageReadout)
        {
            PresentationTick(plane);
            // The incoming lamp and its first seeker report must not wait for
            // the slower fuel, stores and map sampling interval.
            var threats=plane.GetMissileWarningSystem();
            bool active=threats && threats.IsWarning();
            if(active!=warning)nextSample=0;
            warning=active;
            var cm = plane.countermeasureManager == null ? null : plane.countermeasureManager.GetActiveCountermeasure();
            if (Time.unscaledTime < nextSample && cm == displayedCountermeasure && displayedStation == (plane.weaponManager ? plane.weaponManager.currentWeaponStation : null)) return;
            nextSample = Time.unscaledTime + 0.12f;
            float fuel = plane.GetFuelLevel();
            fuelFraction = fuel;
            chaseFuel = "FUEL " + (fuel * 100f).ToString("F0") + "%";
            // SystemStatusDisplay.OnSetFuel uses the raw fraction and blends its two warning colors below 20%.
            if (fuel < .1f) fuelColor = Alert;
            else if (fuel < .2f) fuelColor = Color.Lerp(Caution, Alert, .5f);
            else if (fuel < .5f) fuelColor = Caution;
            else fuelColor = Green;
            gSample = gPilot ? new GSample(currentG,peakG) : default(GSample);
            terrainReading = "AGL " + UnitConverter.AltitudeReading(plane.radarAlt);
            var cockpitBody = plane.CockpitRB();
            verticalSpeedReading = cockpitBody ? "V/S " + UnitConverter.ClimbRateReading(cockpitBody.linearVelocity.y) : null;
            var hq = plane.NetworkHQ;
            score = hq ? Mathf.RoundToInt(hq.factionScore).ToString("000000") : null;
            RefreshContacts(plane);
            warningTypeLine=warning ? SeekerTypes(threats) : null;
            displayedCountermeasure = cm;
            UpdateStores(plane, cm, showDamageReadout);
        }

        private string SeekerTypes(MissileWarning threats)
        {
            warningTypes.Clear();
            foreach (var missile in threats.knownMissiles)
            {
                if (!missile || missile.disabled) continue;
                var seeker = missile.GetComponent<MissileSeeker>();
                if (!seeker) continue;
                string type;
                switch (seeker.GetSeekerType())
                {
                    case "IR": type = "IR"; break;
                    case "ARH": case "SARH": type = "RADAR"; break;
                    case "Optical": case "INS / Opt.": type = "OPTICAL"; break;
                    case "ARAD": type = "ANTI-RADIATION"; break;
                    case "Laser": type = "LASER"; break;
                    case "INS": type = "INERTIAL"; break;
                    default: continue;
                }
                if (!warningTypes.Contains(type)) warningTypes.Add(type);
            }
            return warningTypes.Count == 0 ? null : string.Join(" / ", warningTypes.ToArray());
        }

        internal void Draw(Aircraft plane, Camera camera, bool showTopLeft)
        {
            if (!camera || !camera.enabled) return;
            Rect viewport = camera.pixelRect;
            float scale = Mathf.Min(viewport.width / 1920f, viewport.height / 1080f);
            if (scale <= 0) return;
            canvasScale=scale;
            Vector2 origin = new Vector2(viewport.center.x - 960 * scale, Screen.height - viewport.center.y - 540 * scale);
            var matrix = GUI.matrix;
            var color = GUI.color;
            int depth = GUI.depth;
            try
            {
                GUI.depth = 10;
                GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
                instrumentMatrix=GUI.matrix;
                SetLayoutMode();
                var notices=CockpitAlerts.Active(plane,Alert);
                AdvanceWarnings(notices);
                Group(Layout.Wide?Region.Map:Region.Radar);
                DrawRadar(plane);
                Group(Region.Free);
                ReadFlightInstruments(plane,showTopLeft);
                ReadRoster(plane,origin);
                DisplayFixed(plane,plane.transform,plane.transform.eulerAngles.y,Mathf.Clamp01(plane.GetInputs().throttle),
                    showTopLeft,notices);
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        internal bool Cockpit;
        internal bool ShowForwardCue;

        internal void SetWorldView(Aircraft plane, Camera camera)
        {
            worldAircraft = plane;
            worldCamera = camera;
            // SetWorldView runs before the new aircraft is sampled. A prior
            // aircraft's canvas must never be exposed by the new warm-up.
            world.Show(plane && camera && plane==presentationOwner);
        }

        private void BeforeHudRender()
        {
            var plane = worldAircraft;
            var camera = worldCamera;
            if (!Visible || !plane || !camera || !camera.enabled || Time.frameCount == canvasFrame) return;
            canvasFrame = Time.frameCount;
            Rect viewport = camera.pixelRect;
            float scale = Mathf.Min(viewport.width / 1920f, viewport.height / 1080f);
            if (scale <= 0) return;
            canvasScale=scale;
            world.Begin(viewport, scale);
            world.UpdateForwardCue(ShowForwardCue, Quaternion.Inverse(camera.transform.rotation) * plane.transform.rotation);
            SampleFireControl(plane);
            EnemyColors.PaintCanvas(this);
            var mod = FlightviewPlugin.Instance;
            if (mod) mod.FitChaseRings(plane, camera);
        }

        private static Color Tint(Color color, float alpha) { color.a *= alpha; return color; }

        private void Center(string name, Vector2 point, float w, float h, Color color)
        {
            Sprite(name, new Rect(point.x - w / 2, point.y - h / 2, w, h), color);
        }

        private void Sprite(string name, Rect rect, Color color)
        {
            var artwork = data.Texture(name);
            // Solid strips are geometry. Symbols keep their native aspect at every scale.
            if (name != "solid") rect=Fit(artwork,rect);
            GUI.color = color;
            GUI.DrawTexture(rect, artwork);
        }

        private void SlotText(string name, string value)
        {
            var w = data.Widgets[name];
            string frame = w.Right ? "altitudeFrame" : "speedFrame";
            // The baseline stays put as digits change. Reserve the inward
            // pointer and use the height of a numeral, not the font line.
            var box = data.Widgets[frame].Rect;
            float available = box.width - box.height*.5f - 8f;
            float width = Measure(value, w.Points);
            float height = CapHeight(w.Points);
            // Clamp a large font to both dimensions. Keep the frame and pointer fixed.
            float fit = Mathf.Min(Mathf.Min(1f,(box.height-6f)/Mathf.Max(1f,height)), available / Mathf.Max(1f, width));
            float middle = height * .5f;
            TMPro.TMP_Character native;
            if (data.Typeface.Character(data.Typeface.Font, '0', out native))
            {
                var m = native.glyph.metrics;
                middle = (m.horizontalBearingY - m.height * .5f) * height / NativeCap((TMPro.TMP_FontAsset)native.textAsset);
            }
            float py = box.center.y + middle * fit - height * (1 + fit) * .5f;
            float px = w.Right ? w.Rect.xMax - width * fit : w.Rect.xMin;
            Text(px, py, value, w.Points, InstrumentInk, Mathf.Min(available,width*fit));
        }

        private float canvasScale=1;
        private float CapHeight(float points)
        {
            // Match the flight viewport when the editor preview itself is smaller.
            return Layout.Cap(currentGroup,points,Example?HudLayout.OutputScale:canvasScale);
        }
        private static float NativeCap(TMPro.TMP_FontAsset font)
        {
            return Mathf.Max(1,font.faceInfo.capLine>0?font.faceInfo.capLine:font.faceInfo.ascentLine);
        }

        private float Measure(string text, float points)
        {
            var font=data.Typeface.Font;
            if(string.IsNullOrEmpty(text)) return 0;
            float width=0, height=CapHeight(points);
            foreach(char c in text) {
                TMPro.TMP_Character glyph;
                if(data.Typeface.Character(font,c,out glyph))
                    width+=glyph.glyph.metrics.horizontalAdvance*height/NativeCap((TMPro.TMP_FontAsset)glyph.textAsset);
            }
            return width;
        }
        private void Text(float x,float y,string text,float points,Color color,float maxWidth=0)
        {
            var font=data.Typeface.Font;
            if(string.IsNullOrEmpty(text)) return;
            float width=maxWidth>0 ? Measure(text,points) : 0;
            float fit=maxWidth>0 && width>maxWidth ? maxWidth/width : 1;
            if(Example && currentGroup==sampleGroup && points==samplePoints)ExampleFit=Mathf.Min(ExampleFit,fit);
            float height=CapHeight(points);
            float baseline=y+height*(1f+fit)*.5f;
            if(collectReadouts)
            {
                float span=maxWidth>0 ? width*fit : Measure(text,points);
                readouts.Add(LayoutBox(currentGroup,new Rect(x-2,baseline-height*fit-2,span+4,height*fit+5)));
            }
            foreach(char c in text) {
                NativeTypeface.Letter l=new NativeTypeface.Letter();
                {
                    TMPro.TMP_Character ch;
                    if(!data.Typeface.Character(font,c,out ch)) continue;
                    var source=(TMPro.TMP_FontAsset)ch.textAsset;
                    var g=ch.glyph; var m=g.metrics; var r=g.glyphRect;
                    float scale=height*fit/NativeCap(source);
                    l.Advance=m.horizontalAdvance*scale;
                    if(r.width>0 && r.height>0) {
                        l.Atlas=data.Typeface.Mask(source,g.atlasIndex);
                        l.Left=m.horizontalBearingX*scale; l.Top=m.horizontalBearingY*scale;
                        l.W=m.width*scale; l.H=m.height*scale;
                        l.Uv=new Rect((float)r.x/l.Atlas.width,(float)r.y/l.Atlas.height,(float)r.width/l.Atlas.width,(float)r.height/l.Atlas.height);
                    }
                }
                if(l.W>0 && l.H>0) {
                    var atlas=l.Atlas;
                    var rect=new Rect(x+l.Left,baseline-l.Top,l.W,l.H);
                    var uv=l.Uv;
                    float offset=.9f/Mathf.Max(.60f,canvasScale);
                    var shadow=new Rect(rect.x+offset,rect.y+offset,rect.width,rect.height);
                    var outline=Tint(Color.black,color.a*.78f);
                    GUI.color=outline; GUI.DrawTextureWithTexCoords(shadow,atlas,uv); GUI.color=color; GUI.DrawTextureWithTexCoords(rect,atlas,uv);
                }
                x+=l.Advance;
            }
        }
    }
}
