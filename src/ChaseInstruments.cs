using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace Flightview
{
    internal static partial class PhysicalLayer
    {
        // The HMD faces the view. The other centre and its reticle mount face
        // the aircraft. Leave both anchors alone, including all weapon children.
        private static readonly FieldInfo Horizon=AccessTools.Field(typeof(PhysicalHMDCenter),"attitudeHorizon");
        private static readonly FieldInfo Stick=AccessTools.Field(typeof(PhysicalHUDCenter),"virtualJoystickPos");
        private static readonly Mask rearInk=new Mask(), screenInk=new Mask();
        private static Transform horizon;
        private static Renderer joystick;
        private static PhysicalTargetScreen video;
        private static bool rear,dupVideo;

        private static void ClearChaseInk()
        {
            rearInk.Reset();screenInk.Reset();
            rear=dupVideo=false;
            horizon=null;joystick=null;video=null;
        }
        private static void ConfigureChase(bool chase,bool tracing)
        {
            if(chase!=rear)
            {
                rearInk.Reset();
                rear=chase;
                if(rear)
                {
                    if(horizon)foreach(var r in horizon.GetComponentsInChildren<Renderer>(true))rearInk.Hide(r);
                    // The speed block already carries angle of attack. The
                    // cockpit hover vector otherwise passes through the sight.
                    if(apps!=null)foreach(var app in apps)
                        if(app && (app is PhysicalAoAIndexer || app is PhysicalHoverIndicator))
                            foreach(var r in app.GetComponentsInChildren<Renderer>(true))rearInk.Hide(r);
                }
            }
            bool hide=tracing && video;
            if(hide!=dupVideo)
            {
                screenInk.Reset();dupVideo=hide;
                if(hide)foreach(var r in video.GetComponentsInChildren<Renderer>(true))screenInk.Hide(r);
            }
        }

        // Copy only the root pose of an auxiliary instrument for display. Its
        // needles, input values and enabled flags are refreshed by the game.
        // Return the precise pose supplied by native visor docking before the
        // next update. Never reparent the aircraft's UI or offset a reticle.
        private sealed class Pin
        {
            internal readonly Transform Face;
            private readonly Transform parent;
            private Vector3 mount,previous,projected;
            private Quaternion facing,oldRotation,projectedRotation;
            private bool active;
            internal Pin(Transform t)
            {
                Face=t;parent=t.parent;
                Capture();
            }
            internal void Capture(){mount=Face.localPosition;facing=Face.localRotation;}
            internal void Apply(Transform visor)
            {
                if(!Face || Face.parent!=parent || !Face.gameObject.activeInHierarchy)return;
                previous=Face.localPosition;oldRotation=Face.localRotation;
                Face.SetPositionAndRotation(visor.TransformPoint(mount),visor.rotation*facing);
                projected=Face.localPosition;projectedRotation=Face.localRotation;
                active=true;
            }
            internal void Undo()
            {
                if(!active)return;
                active=false;
                // A new joystick sample or a view switch can already have
                // supplied a replacement. Don't overwrite more recent inputs.
                if(Face && Face.parent==parent && Face.localPosition==projected && Face.localRotation==projectedRotation)
                    Face.SetLocalPositionAndRotation(previous,oldRotation);
            }
        }
        private static readonly ConditionalWeakTable<PhysicalHUDApp[],List<Pin>> originals=
            new ConditionalWeakTable<PhysicalHUDApp[],List<Pin>>();
        private static List<Pin> panels;
        private static Pin input;
        private static List<Pin> Capture(PhysicalHUDApp[] set)
        {
            var held=new List<Pin>(5);
            foreach(var app in set)
            {
                if(!app)continue;
                if(app is PhysicalRPMGauge || app is PhysicalOtherTime || app is PhysicalWingAngleGauge ||
                    app is PhysicalAutopilotIndicator || app is PhysicalTurretAutoIndicator ||
                    app is PhysicalReverseThrustGauge || app is PhysicalTargetScreen)
                    held.Add(new Pin(app.transform));
            }
            return held;
        }

        [HarmonyPatch(typeof(PhysicalHUDAppManager),"Initialize")]
        internal static class RegisterInstruments
        {
            private static void Postfix(PhysicalHUDAppManager __instance)
            {
                // Stock prefabs are direct children of a unit transform at the
                // HUD origin. Save their offsets before the first docking blend.
                var set=__instance.Apps;
                if(set!=null)originals.GetValue(set,Capture);
            }
        }
        private static void ReleasePins()
        {
            if(input!=null)input.Undo();
            if(panels!=null)foreach(var pin in panels)pin.Undo();
        }
        private static void BindChase(PhysicalHUDApp[] set)
        {
            ReleasePins();ClearChaseInk();
            panels=set!=null?originals.GetValue(set,Capture):null;
            var center=root.HUDCenterController;
            var hmd=root.HMDCenterController;
            horizon=hmd?Horizon.GetValue(hmd) as Transform:null;
            joystick=center?Stick.GetValue(center) as Renderer:null;
            input=joystick?new Pin(joystick.transform):null;
            if(set!=null)foreach(var app in set)if(app is PhysicalTargetScreen)video=(PhysicalTargetScreen)app;
        }

        // Camera 2, physical HUD 3, app manager 4. Undo on entry to 3 and
        // project after 4, once the game has finished its own visor blend.

        [HarmonyPatch(typeof(PhysicalHUDAppManager),"LateUpdate")]
        internal static class LevelInstruments
        {
            private static void Postfix(PhysicalHUDAppManager __instance)
            {
                if(!rear || frame!=Time.frameCount || !root || !root.HMDCenterController ||
                    appOwner!=__instance.Aircraft || !ReferenceEquals(__instance.Apps,apps))return;
                var visor=root.HMDCenter;
                if(!visor)return;
                if(panels!=null)foreach(var pin in panels)pin.Apply(visor);
                if(joystick && input!=null && joystick.enabled && joystick.gameObject.activeInHierarchy)
                {
                    input.Capture();
                    input.Apply(visor);
                }
            }
        }
    }
}
