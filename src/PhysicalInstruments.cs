using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;

namespace Flightview
{
    // Read the installed apps after the app manager has refreshed them.
    // Binding on a new aircraft is separate from drawing on every repaint.
    internal static class PhysicalInstruments
    {
        private static PhysicalGearIndicator gear;
        private static PhysicalSpeedGauge speed;
        private static PhysicalThrottleGauge throttle;
        private static PhysicalNozzleGauge nozzle;
        private static PhysicalCustomAxis1Gauge fan;
        private static TMP_Text lower, over, power, nozzleText, stall, terrain, rpm, vrs;
        private static PhysicalAoADisplay aoa;
        private static PhysicalMachIndicator mach;
        private static TMP_Text alphaReading,machReading;
        // The game's two numeric SetText calls do not keep TMP_Text.text
        // current on repeated reads. Use the exact quantized samples written
        // by each app, including its initialization sentinel and refresh rate.
        internal struct AirValue
        {
            internal string Text;
            internal Color Ink;
        }
        private struct AirNumber
        {
            private int previous;
            private string cached;
            internal AirValue Sample(PhysicalHUDApp source,TMP_Text face,FieldInfo field,bool angle)
            {
                if(!On(source) || !face || !face.isActiveAndEnabled || face.color.a<=.01f || field==null)
                    return default(AirValue);
                int n=(int)field.GetValue(source);
                if(angle ? n==int.MinValue : n<0)return default(AirValue);
                if(cached==null || previous!=n)
                {
                    previous=n;
                    cached=(n/(angle?10.0:100.0)).ToString(angle?"F1":"F2",System.Globalization.CultureInfo.InvariantCulture);
                }
                return new AirValue{Text=cached,Ink=face.color};
            }
        }
        private static readonly FieldInfo AngleSample=AccessTools.Field(typeof(PhysicalAoADisplay),"lastAlphaTenths");
        private static readonly FieldInfo MachSample=AccessTools.Field(typeof(PhysicalMachIndicator),"lastMachHundredths");
        private static AirNumber alphaNumber,machNumber;
        private static PhysicalTerrainWarning ground;
        private static PhysicalRPMGauge rotor;
        private static Transform actual, requested;
        private static float split, dead, limit;
        private static bool fades;
        private static readonly FieldInfo Opacity=AccessTools.Field(typeof(PhysicalNozzleGauge),"opacity");
        private static readonly FieldInfo SystemSource=AccessTools.Field(typeof(PhysicalNozzleGauge),"system");

        private static T Read<T>(PhysicalHUDApp app,string name)
        {
            return (T)AccessTools.Field(app.GetType(),name).GetValue(app);
        }

        internal static void Clear()
        {
            gear=null; speed=null; throttle=null; nozzle=null; fan=null;
            lower=over=power=nozzleText=stall=terrain=rpm=vrs=null;
            aoa=null;mach=null;alphaReading=machReading=null;ground=null;rotor=null;
            actual=requested=null;
        }

        internal static void Bind(PhysicalHUDApp app)
        {
            if(app is PhysicalAoADisplay)
            {
                aoa=(PhysicalAoADisplay)app;
                stall=Read<TMP_Text>(app,"stallText");
                alphaReading=Read<TMP_Text>(app,"aoaText");
            }
            else if(app is PhysicalMachIndicator)
            {
                mach=(PhysicalMachIndicator)app;
                machReading=Read<TMP_Text>(app,"machDisplay");
            }
            else if(app is PhysicalTerrainWarning)
            {
                ground=(PhysicalTerrainWarning)app;
                terrain=Read<TMP_Text>(app,"text");
            }
            else if(app is PhysicalRPMGauge)
            {
                rotor=(PhysicalRPMGauge)app;
                rpm=Read<TMP_Text>(app,"rpmWarningText");
                vrs=Read<TMP_Text>(app,"vrsWarningText");
            }
            else if(app is PhysicalGearIndicator)
            {
                gear=(PhysicalGearIndicator)app;
                lower=Read<TMP_Text>(app,"lowerGearDisplay");
                limit=Read<float>(app,"speedLimitMps");
            }
            else if(app is PhysicalSpeedGauge)
            {
                speed=(PhysicalSpeedGauge)app;
                over=Read<TMP_Text>(app,"overspeedDisplay");
            }
            else if(app is PhysicalThrottleGauge)
            {
                throttle=(PhysicalThrottleGauge)app;
                power=Read<TMP_Text>(app,"throttleReading");
            }
            else if(app is PhysicalNozzleGauge)
            {
                nozzle=(PhysicalNozzleGauge)app;
                nozzleText=Read<TMP_Text>(app,"nozzleText");
                actual=Read<Transform>(app,"nozzleIconTransform");
                requested=Read<Transform>(app,"inputAnchor");
                fades=Read<bool>(app,"fade");
            }
            else if(app is PhysicalCustomAxis1Gauge)
            {
                fan=(PhysicalCustomAxis1Gauge)app;
                split=Read<float>(app,"axisSplitPosition");
                dead=Read<float>(app,"idleZone");
            }
        }

        internal static bool Replaces(Component source)
        {
            return source is GearIndicator ? HasGear :
                source is SpeedGauge ? On(speed) :
                source is AoADisplay ? On(aoa) : (source is RPMGauge || source is VRSWarning) && On(rotor);
        }
        private static void Note(TMP_Text label,CockpitAlerts.Position place)
        {
            if(Visible(label))CockpitAlerts.Show(label.text,label.color,place);
        }
        internal static void ReadWarnings(bool sampleTerrain)
        {
            if(On(aoa))Note(stall,CockpitAlerts.Position.Stall);
            if(sampleTerrain && On(ground))Note(terrain,CockpitAlerts.Position.Terrain);
            if(On(rotor)){
                Note(rpm,CockpitAlerts.Position.Rotor);
                Note(vrs,CockpitAlerts.Position.Vortex);
            }
            PhysicalLayer.ReadThreats();
        }
        private static bool On(PhysicalHUDApp app) { return app && app.isActiveAndEnabled; }
        private static bool Visible(TMP_Text t)
        {
            return t && t.isActiveAndEnabled && t.color.a>.01f && !string.IsNullOrWhiteSpace(t.text);
        }
        internal static AirValue Alpha {get{return alphaNumber.Sample(aoa,alphaReading,AngleSample,true);}}
        internal static AirValue Mach {get{return machNumber.Sample(mach,machReading,MachSample,false);}}
        internal static bool HasGear { get { return On(gear); } }
        internal static bool Raise(Aircraft plane)
        {
            return On(gear) && plane.gearState==LandingGear.GearState.LockedExtended &&
                plane.radarAlt>5f && plane.speed>limit;
        }
        internal static TMP_Text Lower { get { return HasGear && Visible(lower) ? lower : null; } }
        internal static TMP_Text Overspeed { get { return On(speed) && Visible(over) ? over : null; } }
        internal static TMP_Text Afterburner
        {
            get {
                return On(throttle) && Visible(power) && power.text=="AFTERBURNER" ? power : null;
            }
        }

        internal static void FanLevels(float value,float neutral,float deadband,out float forward,out float reverse)
        {
            float high=neutral+deadband,low=neutral-deadband;
            forward=high<1 ? Mathf.Clamp01((value-high)/(1-high)) : 0f;
            reverse=low>0 ? Mathf.Clamp01((low-value)/low) : 0f;
        }
        internal static bool Fan(Aircraft plane,out float forward,out float reverse)
        {
            forward=reverse=0f;
            if(!On(fan))return false;
            FanLevels(plane.GetInputs().customAxis1,split,dead,out forward,out reverse);
            return true;
        }

        internal struct NozzlePose
        {
            internal string Caption;
            internal float Angle, Demand, Alpha;
        }
        internal static bool Nozzle(out NozzlePose pose)
        {
            pose=default(NozzlePose);
            if(!On(nozzle) || !actual || !requested || SystemSource.GetValue(nozzle)==null)return false;
            pose.Alpha=fades ? Mathf.Clamp01((float)Opacity.GetValue(nozzle)) : 1f;
            if(pose.Alpha<=.01f)return false;
            pose.Angle=-actual.localEulerAngles.z;
            pose.Demand=-requested.localEulerAngles.z;
            if(Visible(nozzleText))pose.Caption=nozzleText.text;
            return true;
        }
    }
}
