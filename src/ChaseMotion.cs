using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
    // The host tests suspension travel (including on carriers). Never infer
    // contact from gear commands, radio altitude, airspeed or a cached collider.
    internal sealed class RunwayBank
    {
        private struct Contact
        {
            internal LandingGear Gear;
            internal AeroPart Part;
            internal Transform[] Wheels;
        }
        private static readonly FieldInfo wheels=AccessTools.Field(typeof(LandingGear),"wheels");
        private static readonly FieldInfo attached=AccessTools.Field(typeof(LandingGear),"attachedPart");
        private static readonly FieldInfo owner=AccessTools.Field(typeof(LandingGear),"aircraft");
        private Aircraft plane;
        private Contact[] contacts;
        private float progress, hold;

        internal void Clear()
        {
            plane=null;
            contacts=null;
            progress=hold=0;
        }

        private void Bind(Aircraft craft)
        {
            var gears=craft.GetComponentsInChildren<LandingGear>(true);
            contacts=new Contact[gears.Length];
            plane=craft;
            for(int i=0;i<gears.Length;i++)
            {
                var gear=gears[i];
                if(!gear || owner.GetValue(gear) as Aircraft!=craft)continue;
                contacts[i]=new Contact { Gear=gear, Part=attached.GetValue(gear) as AeroPart,
                    Wheels=wheels.GetValue(gear) as Transform[] };
            }
        }

        internal bool Supported(Aircraft craft)
        {
            if(!craft || craft.disabled || wheels==null || attached==null || owner==null)return false;
            if(plane!=craft || contacts==null)Bind(craft);
            int count=0;
            foreach(var contact in contacts)
            {
                if(!contact.Gear || !contact.Gear.isActiveAndEnabled || !contact.Part ||
                    contact.Part.IsDetached() || contact.Part.parentUnit!=craft ||
                    !contact.Gear.WeightOnWheel(.05f))continue;
                // A dual-wheel bogie shares one suspension signal. Count its
                // actual wheels, irrespective of the current visual LOD.
                if(contact.Wheels==null || contact.Wheels.Length==0)continue;
                foreach(var wheel in contact.Wheels)
                    if(wheel && ++count>=2)return true;
            }
            return false;
        }

        // 1 in flight, 0 when settled. The short release delay bridges
        // transient unloads over pavement seams without delaying touchdown.
        internal float AirWeight(Aircraft craft,float dt)
        {
            bool entering=craft!=plane || contacts==null;
            bool loaded=Supported(craft);
            dt=Mathf.Max(dt,0f);
            if(entering)progress=loaded?1f:0f;
            if(loaded)hold=.12f;
            else
            {
                float wait=Mathf.Min(hold,dt);
                dt-=wait;
                hold-=wait;
            }
            progress=Mathf.MoveTowards(progress,loaded?1f:0f,dt/(loaded?.32f:.40f));
            return 1f-progress*progress*(3f-2f*progress);
        }

        internal static Quaternion Attitude(Quaternion craft,float air)
        {
            if(air>=1f)return craft;
            Vector3 forward=craft*Vector3.forward;
            if(forward.x*forward.x+forward.z*forward.z<.0001f)return craft;
            var level=Quaternion.LookRotation(forward,Vector3.up);
            return air<=0 ? level : Quaternion.Slerp(level,craft,air);
        }
    }

    // The game runs its normal camera state even during the handoff. The
    // temporary offset is removed before its next update, so it cannot become
    // input to the host's smoothing, pivot, collision or cockpit-detach logic.
    internal sealed class CrashHandoff
    {
        private const float Duration=.60f;
        private CameraStateManager manager;
        private Aircraft pilot;
        private Camera lens;
        private CameraBaseState branch;
        private bool armed, painted;
        private GlobalPosition start, restoreWorld;
        private Vector3 displacement, restoreLocal;
        private Quaternion rotation, restoreRotation;
        private Transform parent;
        private float fov, restoreFov, elapsed;
        internal bool Returning { get; private set; }

        internal void Note(CameraStateManager cam,Aircraft plane)
        {
            manager=cam; pilot=plane; lens=cam.mainCamera;
            start=cam.transform.position.ToGlobalPosition();
            rotation=cam.transform.rotation;
            fov=lens.fieldOfView;
            armed=true; Returning=painted=false; branch=null;
        }

        internal static bool Crashed(Aircraft craft)
        {
            return !craft || craft.disabled || !craft.cockpit || craft.cockpit.IsDetached();
        }

        internal void Release()
        {
            if(!armed)return;
            armed=false;
            if(!manager || !lens || !Crashed(pilot)){Cancel();return;}
            Returning=true;
            elapsed=0;
        }

        internal void Restore()
        {
            if(!painted)return;
            painted=false;
            if(!manager || manager.mainCamera!=lens || !lens || manager.currentState!=branch ||
                manager.transform.parent!=parent)return;
            if(parent)manager.transform.localPosition=restoreLocal;
            else manager.transform.position=restoreWorld.ToLocalPosition();
            manager.transform.localRotation=restoreRotation;
            lens.fieldOfView=restoreFov;
        }

        internal void Cancel()
        {
            Restore();
            armed=Returning=false;
            manager=null; lens=null; pilot=null; parent=null; branch=null;
        }

        internal void Render(CameraStateManager cam,float dt)
        {
            if(!Returning || painted)return;
            if(!cam || cam!=manager || !lens || cam.mainCamera!=lens ||
                (cam.followingUnit && cam.followingUnit!=pilot) ||
                (pilot && !Crashed(pilot)) || cam.currentState==null)
            {
                Cancel();return;
            }
            var t=cam.transform;
            if(branch==null)
            {
                if(cam.currentState!=cam.chaseState && cam.currentState!=cam.orbitState &&
                    !(cam.currentState==cam.freeState && !cam.followingUnit)){Cancel();return;}
                branch=cam.currentState;
                // In world space a floating-origin shift must never look like
                // a jump. Decay only the initial difference from the live pose.
                displacement=start.ToLocalPosition()-t.position;
                rotation=Quaternion.Inverse(t.rotation)*rotation;
                fov-=lens.fieldOfView;
            }
            else
            {
                if(cam.currentState!=branch){Cancel();return;}
                elapsed+=Mathf.Max(0f,dt);
            }
            if(elapsed>=Duration){Cancel();return;}
            parent=t.parent; restoreLocal=t.localPosition; restoreRotation=t.localRotation;
            if(!parent)restoreWorld=t.position.ToGlobalPosition();
            restoreFov=lens.fieldOfView;
            float x=elapsed/Duration;
            float weight=1f-x*x*(3f-2f*x);
            t.SetPositionAndRotation(t.position+displacement*weight,
                t.rotation*Quaternion.Slerp(Quaternion.identity,rotation,weight));
            lens.fieldOfView=Mathf.Clamp(restoreFov+fov*weight,1f,179f);
            painted=true;
        }
    }
}
