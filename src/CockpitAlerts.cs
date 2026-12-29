using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;

namespace Flightview
{
    // Listen to the native instrument instances. They own threshold, flashing, theme and audio.
    [HarmonyPatch]
    internal static class CockpitAlerts
    {
        internal enum Position { General, Speed, Gear, FlightMode, Approach, Power, Rotor, Vortex, Terrain, Stall, Threat, Incoming, Damage, Fuel, Stores, Propulsion, Hook }

        internal struct Notice
        {
            internal string Text;
            internal Color Color;
            internal Position Location;
            internal bool Severe;
        }

        private sealed class Source
        {
            internal Component Instrument;
            internal Aircraft Plane;
            internal TMP_Text Text;
            internal GameObject Indicator;
            internal string Fallback;
            internal bool StatusLamp, GearLamp;
            internal float RaiseGearSpeed;
            internal ICollection Events;
        }

        private static readonly List<Source> sources = new List<Source>();
        private static readonly List<Notice> notices = new List<Notice>();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var t in new[] {typeof(AoADisplay), typeof(GearIndicator), typeof(SpeedGauge),
                typeof(RPMGauge), typeof(VRSWarning), typeof(SystemStatusDisplay)})
                yield return AccessTools.Method(t, "Initialize", new[] { typeof(Aircraft) });
        }

        private static void Postfix(HUDApp __instance, Aircraft __0)
        {
            Remove(__instance);
            if (!__0) return;
            if (__instance is SystemStatusDisplay)
            {
                foreach (string key in new[] {"systemEngineTxt", "systemGearTxt"})
                    Add(__instance, __0, key, null, true);
            }
            else if (__instance is AoADisplay) Add(__instance, __0, "stallText");
            else if (__instance is GearIndicator)
            {
                var label = (TMP_Text)AccessTools.Field(typeof(GearIndicator), "lowerGearText").GetValue(__instance);
                var limit = (float)AccessTools.Field(typeof(GearIndicator), "speedLimit").GetValue(__instance);
                sources.Add(new Source { Instrument = __instance, Plane = __0, Text = label, RaiseGearSpeed = limit });
            }
            else if (__instance is SpeedGauge) Add(__instance, __0, "overspeedDisplay");
            else if (__instance is RPMGauge) Add(__instance, __0, "warningObject", "RPM");
            else if (__instance is VRSWarning) Add(__instance, __0, "warningObject", "VRS");
        }

        private static void Remove(Component instrument)
        {
            sources.RemoveAll(s => !s.Instrument || !s.Plane || s.Instrument == instrument);
        }

        private static void Add(Component instrument, Aircraft plane, string field, string fallback = null, bool lamp = false)
        {
            object signal = AccessTools.Field(instrument.GetType(), field).GetValue(instrument);
            var indicator = signal as GameObject;
            var text = indicator ? indicator.GetComponentInChildren<TMP_Text>(true) : signal as TMP_Text;
            if (text || indicator)
                sources.Add(new Source { Instrument = instrument, Plane = plane, Text = text,
                    Indicator = indicator, Fallback = fallback, StatusLamp = lamp, GearLamp = field == "systemGearTxt" });
        }

        [HarmonyPatch(typeof(RadarWarning), "Start")]
        private static class Radar
        {
            private static void Postfix(RadarWarning __instance, Aircraft ___aircraft, ICollection ___radarWarningIcons, ICollection ___jammingIcons)
            {
                Remove(__instance);
                if (!___aircraft) return;
                sources.Add(new Source { Instrument = __instance, Plane = ___aircraft, Events = ___radarWarningIcons, Fallback = "RADAR WARNING" });
                sources.Add(new Source { Instrument = __instance, Plane = ___aircraft, Events = ___jammingIcons, Fallback = "JAMMING" });
            }
        }

        internal static void Show(string label, Color color, Position location = Position.General)
        {
            if (string.IsNullOrEmpty(label) || color.a <= 0) return;
            if(location!=Position.Incoming)foreach (var n in notices) if (n.Text == label) return;
            notices.Add(new Notice { Text = label, Color = color, Location = location });
        }

        // Preserve the host's order and expiry. No timer or duplicate alert queue.
        private static string lastReport=string.Empty;
        private static Notice[] reportLines=new Notice[0];
        private static bool Unchanged(System.Text.StringBuilder source)
        {
            if(source.Length!=lastReport.Length)return false;
            for(int i=0;i<source.Length;i++)if(source[i]!=lastReport[i])return false;
            return true;
        }

        // Route known short status messages using the stock action strings.
        // Unknown, long or localized messages retain the normal system lane.
        private static Position Destination(string line)
        {
            if(line.StartsWith("Thrust mode set to ") || line.StartsWith("Vectoring Mode set to ") ||
                line.StartsWith("Wing sweep set to "))return Position.Propulsion;
            if(line.StartsWith("Refueled by ") || line.StartsWith("Fuel leak detected"))return Position.Fuel;
            if(line.StartsWith("Tail Hook ") || (line.StartsWith("Caught ") && line.EndsWith(" Wire")))return Position.Hook;
            if(line.StartsWith("Turrets set to ") || line.EndsWith(" Turret under pilot control") ||
                line.StartsWith("Chaff rearmed by ") || line.StartsWith("Flares rearmed by ") ||
                line.StartsWith("Weapon safety lock ") || line=="Guns Split" || line=="All Guns Linked")return Position.Stores;
            return Position.General;
        }
        private static Notice ParseReport(string source)
        {
            string line=source.Trim();
            var notice=new Notice();
            // StatusDisplay wraps the entire failure in the active theme's
            // eight-digit RGBA. Preserve that color even after markup removal.
            bool tint=line.StartsWith("<color=#") && line.Length>24 && line[16]=='>' &&
                line.EndsWith("</color>") && ColorUtility.TryParseHtmlString(line.Substring(7,9),out notice.Color);
            var text=System.Text.RegularExpressions.Regex.Replace(line,
                @"</?(?:b|i|u|color|size|alpha)(?:=[^>]+)?>",string.Empty,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            if(string.Equals(text,"AIRBRAKE",System.StringComparison.OrdinalIgnoreCase) ||
               text=="Auto Hover Enabled" || text=="Auto Hover Disabled" ||
               string.Equals(text,"Flight assist Enabled",System.StringComparison.OrdinalIgnoreCase) ||
               string.Equals(text,"Flight assist Disabled",System.StringComparison.OrdinalIgnoreCase))return default(Notice);
            notice.Text=text;
            notice.Location=tint?Position.Damage:Destination(text);
            return notice;
        }

        private static void Actions(Color color,bool showAssist,bool hasRadar)
        {
            var feed=AircraftActionsReport.i;
            var source=feed ? feed.CurrentText : null;
            if(source==null || source.Length==0)return;
            if(!Unchanged(source))
            {
                lastReport=source.ToString();
                var rows=lastReport.Split(new[]{'\r','\n'},System.StringSplitOptions.RemoveEmptyEntries);
                reportLines=System.Array.ConvertAll(rows,ParseReport);
            }
            for(int i=reportLines.Length-1;i>=0;--i)
            {
                var row=reportLines[i];
                string text=row.Text;
                if(string.IsNullOrEmpty(text))continue;
                if(hasRadar && (text=="Radar Armed" || text=="Radar Disarmed"))continue;
                if(showAssist && text.IndexOf("assist",System.StringComparison.OrdinalIgnoreCase)>=0 &&
                    text.IndexOf("disabled",System.StringComparison.OrdinalIgnoreCase)>=0)continue;
                Show(text,row.Location==Position.Damage?row.Color:color,row.Location);
            }
        }

        private static Position SourcePosition(Component source)
        {
            if(source is AoADisplay)return Position.Stall;
            if(source is SpeedGauge)return Position.Speed;
            if(source is RPMGauge)return Position.Rotor;
            if(source is VRSWarning)return Position.Vortex;
            return Position.General;
        }

        // A zero input and a cached throttle label are both possible while
        // every panel is shut. Read the same extension used for physical drag.
        private static readonly FieldInfo opening=AccessTools.Field(typeof(Airbrake),"openAmount");
        private static readonly FieldInfo brakePart=AccessTools.Field(typeof(Airbrake),"part");
        private static Aircraft brakeOwner;
        private static Airbrake[] brakes;
        internal static void ReleaseBrakes()
        {
            brakeOwner=null;
            brakes=null;
        }
        private static bool BrakeDeployed(Aircraft plane)
        {
            if(!plane || plane.disabled || opening==null || brakePart==null)return false;
            if(brakeOwner!=plane || brakes==null)
            {
                brakeOwner=plane;
                brakes=plane.GetComponentsInChildren<Airbrake>(true);
            }
            foreach(var brake in brakes)
            {
                if(!brake || !brake.isActiveAndEnabled || !((float)opening.GetValue(brake)>0f))continue;
                var part=brakePart.GetValue(brake) as UnitPart;
                if(part && part.parentUnit==plane && !part.IsDetached())return true;
            }
            return false;
        }

        // The cockpit lamp owns the timing and the eligibility checks (gear,
        // radar height and speed). Its on-event is audio-limited to 15 seconds.
        // Reading the live flag lets PULL UP stay on through the lamp's blink,
        // including subsequent hazards before another sound is due.
        private static readonly FieldInfo terrainActive=AccessTools.Field(typeof(CockpitWarningLights),"terrainWarningActive");
        private static readonly FieldInfo terrainSource=AccessTools.Field(typeof(CockpitWarningLights),"terrainWarning");
        private static bool ReadTerrain(Aircraft plane,Color alert)
        {
            var lights=plane.cockpitWarningLights;
            if(!lights || terrainActive==null || terrainSource==null)return false;
            if(plane.disabled || !lights.isActiveAndEnabled)return true;
            var system=terrainSource.GetValue(lights) as TerrainWarningSystem;
            if(system==null)return false;
            if((bool)terrainActive.GetValue(lights))
                notices.Add(new Notice{Location=Position.Terrain,Text="PULL UP",Color=alert,Severe=system.Urgency>2f});
            return true;
        }

        internal static List<Notice> Active(Aircraft plane, Color alert)
        {
            notices.Clear();
            var controls = plane.GetControlsFilter();
            var group = ThemeManager.Active;
            var theme = group ? group.ColorTheme : null;
            Color advisory = theme ? theme.AllClear : Color.green;
            bool assistOff=!plane.flightAssist && controls.HasFlightAssist();
            if(assistOff)Show("FLIGHT ASSIST OFF", advisory, Position.FlightMode);
            if (controls.IsAutoHoverEnabled()) Show("AUTO HOVER", advisory, Position.FlightMode);
            bool physical=PhysicalLayer.Active(plane);
            bool hasGear=physical && PhysicalInstruments.HasGear, gearWarning=false;
            bool lamp=ReadTerrain(plane,alert);
            bool braking=BrakeDeployed(plane);
            if(braking)Show("AIRBRAKE",advisory,Position.Power);
            if(physical)
            {
                var power=PhysicalInstruments.Afterburner;
                if(!braking && power && plane.GetInputs().throttle>=.999f)
                    Show(power.text,power.color,Position.Power);
                var over=PhysicalInstruments.Overspeed;
                if(over)Show(over.text,over.color,Position.Speed);
                PhysicalInstruments.ReadWarnings(!lamp);
                var lower=PhysicalInstruments.Lower;
                if(PhysicalInstruments.Raise(plane))
                {
                    Show("RAISE GEAR",alert,Position.Approach); gearWarning=true;
                }
                else if(lower)
                {
                    Show(lower.text,lower.color,Position.Approach); gearWarning=true;
                }
            }
            foreach (var s in sources)
            {
                if (!s.Instrument || s.Plane != plane) continue;
                // Prefer the current physical app. Retain specific legacy signals when an aircraft lacks that app.
                if(physical && s.Events==null && ((!s.StatusLamp && PhysicalInstruments.Replaces(s.Instrument)) ||
                    (s.GearLamp && PhysicalInstruments.HasGear))) continue;
                bool gearInstrument = s.Instrument is GearIndicator;
                hasGear |= gearInstrument;
                if (gearInstrument && plane.gearState == LandingGear.GearState.LockedExtended &&
                    plane.speed > s.RaiseGearSpeed)
                {
                    Show("RAISE GEAR",alert,Position.Approach);
                    gearWarning = true;
                    continue;
                }
                if (s.Events != null)
                {
                    if (s.Events.Count != 0) Show(s.Fallback, alert,Position.Threat);
                    continue;
                }
                if (s.Indicator && !s.Indicator.activeSelf) continue;
                if (!s.Text) { if (s.Indicator) Show(s.Fallback, alert, SourcePosition(s.Instrument)); continue; }
                if (!s.Text.enabled || !s.Text.gameObject.activeSelf) continue;
                var color = s.Text.color;
                if (s.StatusLamp && (!theme || (color != theme.Warning && color != theme.Alert &&
                    color != Color.Lerp(theme.Warning, theme.Alert, .5f)))) continue;
                bool gear = gearInstrument || s.GearLamp;
                if (gear && !string.IsNullOrEmpty(s.Text.text) && color.a > 0) gearWarning = true;
                Show(s.Text.text, color, gearInstrument ? Position.Approach : gear ? Position.Gear : s.StatusLamp ? Position.Damage : SourcePosition(s.Instrument));
            }
            if (hasGear && !gearWarning)
            {
                switch (plane.gearState)
                {
                    case LandingGear.GearState.LockedExtended: Show("GEAR DOWN", advisory, Position.Gear); break;
                    case LandingGear.GearState.Extending: Show("GEAR EXTENDING", advisory, Position.Gear); break;
                    case LandingGear.GearState.Retracting: Show("GEAR RETRACTING", advisory, Position.Gear); break;
                }
            }
            // Persistent signals own their instrument positions before the transient log.
            Actions(PhysicalLayer.ActionColor(advisory),assistOff,plane.radar);
            return notices;
        }
    }
}
