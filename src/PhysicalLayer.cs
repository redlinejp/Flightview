using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;

namespace Flightview
{
    // CameraStateManager runs at 2, the physical HUD at 3 and its app and
    // marker managers at 4 and 8. Never change the global camera or HUD mode.
    [HarmonyPatch(typeof(PhysicalHUDRoot), "LateUpdate")]
    internal static partial class PhysicalLayer
    {
        private static readonly FieldInfo Readout = AccessTools.Field(typeof(PhysicalHMDCenter), "bearingReadout");
        private static readonly FieldInfo Horizon=AccessTools.Field(typeof(PhysicalHMDCenter),"attitudeHorizon");

        // Remember only renderers we actually changed. Neither the app's
        // enable/disable logic nor its simulation/data bindings are suspended.
        private sealed class Mask
        {
            private readonly List<Renderer> changed = new List<Renderer>();
            private readonly List<TMP_Text> labels = new List<TMP_Text>();
            private readonly List<TMP_SubMesh> pieces = new List<TMP_SubMesh>();
            internal void Hide(Renderer renderer)
            {
                if(!renderer || renderer.forceRenderingOff) return;
                changed.Add(renderer);
                renderer.forceRenderingOff=true;
            }
            internal void HideText(TMP_Text label)
            {
                if(!label || labels.Contains(label))return;
                Hide(label.GetComponent<Renderer>());
                labels.Add(label);
                // TextMesh Pro renders unsupported characters (alpha, degrees)
                // on separate meshes. They can first appear after app binding.
                HideFallback(label);
                label.OnPreRenderText+=TextRebuilt;
            }
            private void TextRebuilt(TMP_TextInfo info)
            {
                if(info!=null && info.materialCount>1 && info.textComponent)
                    HideFallback(info.textComponent);
            }
            private void HideFallback(TMP_Text label)
            {
                label.GetComponentsInChildren<TMP_SubMesh>(true,pieces);
                foreach(var child in pieces)
                    if(child && child.textComponent==label)Hide(child.renderer);
                pieces.Clear();
            }
            internal void Reset()
            {
                foreach(var label in labels)if(label)label.OnPreRenderText-=TextRebuilt;
                labels.Clear();
                foreach(var renderer in changed) if(renderer) renderer.forceRenderingOff=false;
                changed.Clear();
            }
        }

        private static readonly Mask instruments=new Mask(), appInk=new Mask(), threatInk=new Mask();
        private static readonly FieldInfo Report=AccessTools.Field(typeof(PhysicalHUDRoot),"aircraftActions");
        private static readonly FieldInfo ReportFace=AccessTools.Field(typeof(PhysicalAircraftActions),"actionsText");
        private static readonly FieldInfo ReportBacking=AccessTools.Field(typeof(PhysicalAircraftActions),"background");
        private static readonly Mask reportInk=new Mask();
        private static PhysicalAircraftActions reportOwner;
        private static TMP_Text reportLabel;
        internal static Color ActionColor(Color fallback)
        {
            return reportLabel && reportLabel.color.a>.01f ? reportLabel.color : fallback;
        }
        private static readonly FieldInfo ActiveThreats=AccessTools.Field(typeof(PhysicalThreatDisplayOverlay),"activeThreats");
        private static readonly FieldInfo ThreatText=AccessTools.Field(typeof(PhysicalThreatItem),"threatText");
        private static readonly List<TMP_Text> threatLabels=new List<TMP_Text>();
        private static readonly Dictionary<PhysicalThreatItem,TMP_Text> threatSources=new Dictionary<PhysicalThreatItem,TMP_Text>();
        private static PhysicalThreatDisplayOverlay threatOwner;
        private static int threatFrame=-1;
        private static PhysicalHUDRoot root;
        private static PhysicalHUDApp[] apps;
        private static PhysicalHMDCenter visor;
        private static readonly Mask visorInk=new Mask();
        private static TMP_Text bearing;
        private static int frame=-1;
        internal static TMP_FontAsset Font { get { return bearing ? bearing.font : null; } }
        private static Aircraft appOwner;
        internal static bool PhysicalMode { get { return HUDModeManager.i && HUDModeManager.i.IsPhysical3D; } }

        internal static CameraMode ModeForHud(CameraMode actual,bool rear)
        {
            return rear && actual==CameraMode.chase ? CameraMode.cockpit : actual;
        }

        private static CameraMode InstrumentMode()
        {
            var mod=FlightviewPlugin.Instance;
            return ModeForHud(CameraStateManager.cameraMode,mod && mod.RearHud);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            // The stock early return in chase disables both the overlay and the
            // weapon-state update. Broaden only its cockpit predicate for our rear view.
            var mode=AccessTools.Field(typeof(CameraStateManager),"cameraMode");
            var read=AccessTools.Method(typeof(PhysicalLayer),"InstrumentMode");
            int matches=0;
            foreach(var ins in code)
            {
                if(ins.opcode==OpCodes.Ldsfld && Equals(ins.operand,mode))
                {
                    ins.opcode=OpCodes.Call;
                    ins.operand=read;
                    ++matches;
                }
                yield return ins;
            }
            if(matches!=1) throw new MissingFieldException("Physical HUD view gate changed.");
        }

        private static void Prefix(){ReleasePins();}

        private static void Postfix(PhysicalHUDRoot __instance)
        {
            var mod=FlightviewPlugin.Instance;
            if(!mod || !mod.OwnsHud || !PhysicalMode ||
               !__instance.CurrentAircraft || !GameManager.IsLocalAircraft(__instance.CurrentAircraft) ||
               !__instance.HUDOverlayCamera || !__instance.HUDOverlayCamera.isActiveAndEnabled)
            {
                Restore();
                return;
            }
            if(root!=__instance)
            {
                Restore();
                root=__instance;
                var center=root.HUDCenterController;
                if(center)
                {
                    instruments.Hide(center.CompassTapeRenderer);
                    instruments.Hide(center.CompassInRenderer);
                    instruments.Hide(center.PitchLadderRenderer);
                    instruments.Hide(center.WaterlineRenderer);
                    instruments.Hide(center.FlightPathRenderer);
                }
            }
            var hmd=root.HMDCenterController;
            if(!ReferenceEquals(hmd,visor))
            {
                visorInk.Reset();
                visor=hmd;
                bearing=visor?Readout.GetValue(visor) as TMP_Text:null;
                if(visor)
                {
                    visorInk.HideText(bearing);
                    // The small horizon disc and cross share a mount. Leave the
                    // compass, visor anchors, target arrow and weapon sights alone.
                    var horizon=Horizon==null?null:Horizon.GetValue(visor) as Transform;
                    if(horizon)foreach(var r in horizon.GetComponentsInChildren<Renderer>(true))visorInk.Hide(r);
                }
            }
            // The host can recreate the temporary action reporter when changing aircraft.
            var report=AircraftActionsReport.i ? Report.GetValue(root) as PhysicalAircraftActions : null;
            if(!ReferenceEquals(reportOwner,report))
            {
                reportInk.Reset();
                reportOwner=report;
                reportLabel=report ? ReportFace.GetValue(report) as TMP_Text : null;
                if(reportLabel)
                {
                    reportInk.HideText(reportLabel);
                    reportInk.Hide(ReportBacking.GetValue(report) as Renderer);
                }
            }
            frame=Time.frameCount;
            var manager=PhysicalHUDAppManager.i;
            var next=manager && manager.Aircraft==root.CurrentAircraft ? manager.Apps : null;
            if(!ReferenceEquals(apps,next) || appOwner!=root.CurrentAircraft)
            {
                appOwner=root.CurrentAircraft;
                BindApps(next);
            }
            ConfigureChase(mod.RearHud,mod.Trace!=null && mod.Trace.ReplacesFloatingScreen);
        }

        private static void BindApps(PhysicalHUDApp[] current)
        {
            appInk.Reset();
            apps=current;
            BindChase(current);
            PhysicalInstruments.Clear();
            if(current==null)return;
            foreach(var app in current)
            {
                if(!app)continue;
                PhysicalInstruments.Bind(app);
                if(app is PhysicalAoADisplay || app is PhysicalMachIndicator)
                {
                    // Transfer only the enabled readings. The engine still owns
                    // angle, Mach, text refresh, stall warning and audio.
                    var value=AccessTools.Field(app.GetType(),app is PhysicalAoADisplay ? "aoaText" : "machDisplay").GetValue(app) as TMP_Text;
                    if(value)
                    {
                        appInk.HideText(value);
                        appInk.HideText(AccessTools.Field(app.GetType(),"labelText").GetValue(app) as TMP_Text);
                    }
                    if(app is PhysicalAoADisplay)
                        appInk.HideText(AccessTools.Field(app.GetType(),"stallText").GetValue(app) as TMP_Text);
                    continue;
                }
                if(app is PhysicalRPMGauge)
                {
                    foreach(var field in new[]{"rpmAlert","vrsAlert"}){
                        var block=AccessTools.Field(app.GetType(),field).GetValue(app) as Transform;
                        if(block)foreach(var r in block.GetComponentsInChildren<Renderer>(true))appInk.Hide(r);
                    }
                    continue;
                }
                if(!(app is PhysicalTerrainWarning || app is PhysicalCustomAxis1Gauge || app is PhysicalNozzleGauge ||
                     app is PhysicalAltitudeGauge || app is PhysicalSpeedGauge ||
                          app is PhysicalGIndicator || app is PhysicalClimbrateGauge || app is PhysicalGearIndicator ||
                          app is PhysicalBearing || app is PhysicalFuelGauge || app is PhysicalThrottleGauge ||
                          app is PhysicalWeaponIndicator || app is PhysicalCounterMeasureIndicator ||
                          app is PhysicalGameTime || app is PhysicalLoadingScreen)) continue;
                foreach(var renderer in app.GetComponentsInChildren<Renderer>(true)) appInk.Hide(renderer);
                // Includes the aircraft-mounted bearing app as well as the visor readout.
                foreach(var label in app.GetComponentsInChildren<TextMeshPro>(true)) appInk.HideText(label);
            }
        }

        internal static bool Active(Aircraft plane)
        {
            return frame==Time.frameCount && root && root.CurrentAircraft==plane && plane;
        }

        // Only transfer the stack's lettering. Keep independently steered defense cues live.
        [HarmonyPatch(typeof(PhysicalThreatDisplayOverlay),"LateUpdate")]
        internal static class ThreatRows
        {
            private static void Postfix(PhysicalThreatDisplayOverlay __instance)
            {
                var mod=FlightviewPlugin.Instance;
                if(!mod || !mod.OwnsHud || !PhysicalMode){ClearThreats();return;}
                if(threatOwner!=__instance){ClearThreats();threatOwner=__instance;}
                threatLabels.Clear();
                var rows=ActiveThreats.GetValue(__instance) as List<PhysicalThreatItem>;
                if(rows==null)return;
                foreach(var item in rows)
                {
                    if(!item || !item.IsActive)continue;
                    TMP_Text text;
                    if(!threatSources.TryGetValue(item,out text) || !text)
                    {
                        text=ThreatText.GetValue(item) as TMP_Text;
                        if(!text)continue;
                        threatSources[item]=text;
                        foreach(var r in item.GetComponentsInChildren<Renderer>(true))threatInk.Hide(r);
                    }
                    if(text.isActiveAndEnabled && text.color.a>.01f)threatLabels.Add(text);
                }
                threatFrame=Time.frameCount;
            }
        }

        internal static void ReadThreats()
        {
            if(threatFrame!=Time.frameCount)return;
            foreach(var text in threatLabels)
                if(text)CockpitAlerts.Show(text.text,text.color,CockpitAlerts.Position.Incoming);
        }
        private static void ClearThreats()
        {
            threatInk.Reset();threatLabels.Clear();threatSources.Clear();
            threatOwner=null;threatFrame=-1;
        }

        internal static void Restore()
        {
            ClearThreats();
            if(ReferenceEquals(root,null))return;
            ReleasePins();ClearChaseInk();
            panels=null;input=null;
            instruments.Reset();
            reportInk.Reset();
            reportOwner=null;reportLabel=null;
            appInk.Reset();
            visorInk.Reset();visor=null;bearing=null;
            root=null;
            apps=null;
            appOwner=null;
            PhysicalInstruments.Clear();
            frame=-1;
        }
    }

    // These coexist with the legacy hooks. The game chooses exactly one weapon
    // state when changing HUD mode. Read the native result after its own update.
    [HarmonyPatch(typeof(PhysicalHUDMissileState),"UpdateWeaponDisplay")]
    internal static class PhysicalMissileCues
    {
        private static void Postfix(Aircraft __0,List<Unit> __1,WeaponStation ___weaponStation,
            bool ___hidden,bool ___allRequirementsMet,TextMeshPro ___hint,Unit ___farTarget)
        {
            WeaponCues.Note(__0,___weaponStation,__1,___farTarget,true,___hidden,___allRequirementsMet,___hint);
        }
    }

    [HarmonyPatch(typeof(PhysicalHUDLaserGuidedState),"UpdateWeaponDisplay")]
    internal static class PhysicalRocketCues
    {
        private static void Prefix(float ___lastTextDisplay,out float __state)
        {
            __state=___lastTextDisplay;
        }
        private static void Postfix(Aircraft __0,List<Unit> __1,WeaponStation ___weaponStation,
            bool ___hidden,bool ___allRequirementsMet,TextMeshPro ___hint,float ___lastTextDisplay,float __state)
        {
            WeaponCues.NoteRocket(__0,___weaponStation,__1,___hidden,___allRequirementsMet,___hint,
                ___lastTextDisplay!=__state);
        }
    }
}
