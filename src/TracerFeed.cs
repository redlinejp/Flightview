// Flightview's Auto / inset subset of this project's TracerCam 0.4.0.
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
    // Flightview owns only a small render target. The native camera, HUD,
    // audio, time scale and input maps remain under their existing owners.
    internal sealed partial class TracerFeed
    {
        const float PreviewSeconds=3f, ImpactHold=1.65f, MissileLimit=30f;
        enum Phase { Idle, Gun, Missile, Impact }
        readonly FlightviewPlugin plugin;
        Phase phase;
        Aircraft host;
        CameraBaseState source;
        Missile missile;
        BulletSim.Bullet round;
        GlobalPosition point;
        Vector3 forward, right;
        float started;
        bool shown, failed, suspended;
        BaseUnityPlugin standalone;
        FieldInfo externalMode,externalPod,externalShot;

        internal TracerFeed(FlightviewPlugin owner){plugin=owner;}
        internal void FindStandalone()
        {
            PluginInfo info;
            if(Chainloader.PluginInfos.TryGetValue("redlinejp.tracercam",out info) && info.Instance){
                standalone=info.Instance;
                externalMode=AccessTools.Field(standalone.GetType(),"mode");
                externalPod=AccessTools.Field(standalone.GetType(),"lastPod");
                externalShot=AccessTools.Field(standalone.GetType(),"lastFeed");
            }
        }
        // The standalone camera stamps these fields only for live inset frames.
        // Do not reserve space when it is off, between shots or in full screen.
        internal bool ExternalFrame
        {
            get{
                if(!standalone || !standalone.isActiveAndEnabled)return false;
                int frame=Time.frameCount;
                return (externalPod!=null && externalPod.FieldType==typeof(int) && (int)externalPod.GetValue(standalone)==frame)
                    || (externalShot!=null && externalShot.FieldType==typeof(int) && (int)externalShot.GetValue(standalone)==frame);
            }
        }
        bool OtherCamera()
        {
            // The standalone plugin can still take its own full-screen shots.
            // A newer standalone with an unknown state gets priority too.
            return standalone && standalone.isActiveAndEnabled &&
                (externalMode==null || Convert.ToInt32(externalMode.GetValue(standalone))!=0);
        }
        bool Ready
        {
            get{return !failed && !suspended && plugin && plugin.isActiveAndEnabled &&
                plugin.Data.Layout.TraceEnabled && GameManager.gameState==GameState.SinglePlayer &&
                plugin.OwnsHud;}
        }
        internal void Focus(bool focused)
        {
            suspended=!focused;
            if(suspended)Stop();
        }
        internal void Retire()
        {
            if(!plugin.Data.Layout.TraceEnabled)failed=false;
            if((host || feed || podPicture || phase!=Phase.Idle) && !Ready)Stop();
        }
        internal void Stop()
        {
            if(ReferenceEquals(host,null) && ReferenceEquals(feed,null) && ReferenceEquals(picture,null) &&
                ReferenceEquals(podPicture,null) && phase==Phase.Idle && source==null && !subscribed)return;
            Finish();ResetPreview();DestroyInset();
            host=null;source=null;
        }
        void Fail(Exception error)
        {
            failed=true;
            Stop();
            plugin.Notice("TracerCam paused for this session. "+error.Message);
        }
        void Finish()
        {
            flights.Clear();ClearBurst();HideInset();
            phase=Phase.Idle;missile=null;round=null;shown=false;returnAt=0;
        }

        // Accept only the local pilot's rounds, after the flight camera has
        // established ownership. Remote fire never arms or refreshes a shot.
        internal void Launched(Unit owner,List<BulletSim.Bullet> bullets)
        {
            if(!host || owner!=host || bullets==null || bullets.Count==0)return;
            try {
                var b=bullets[bullets.Count-1];
                if(b==null || !b.active || !Ready || !AcceptRound())return;
                if(phase!=Phase.Idle && !b.tracer)return;
                if(b.tracer && (phase==Phase.Missile || phase==Phase.Gun)){QueueTracer(b);return;}
                FollowRound(b,Time.unscaledTime);
            }catch(Exception e){Fail(e);}
        }
        internal void Released(Missile m)
        {
            if(!host || !m || m.disabled || m.owner!=host)return;
            try{if(Ready)NewMissile(m);}catch(Exception e){Fail(e);}
        }
        internal void Explosion(Missile m)
        {
            if(phase==Phase.Idle || !m || m.owner!=host)return;
            try{
                Forget(m);
                if(phase==Phase.Missile && missile==m && !m.disabled && !Resume())Impact(m.transform.GlobalPosition());
            }catch(Exception e){Fail(e);}
        }
        void Impact(GlobalPosition where)
        {
            point=where;phase=Phase.Impact;started=Time.unscaledTime;
        }

        internal void Compose(CameraStateManager cam)
        {
            if(cam!=CameraStateManager.i)return;
            try{
                Aircraft local;
                if(!Ready || !cam || !cam.mainCamera || !cam.mainCamera.enabled ||
                    !GameManager.GetLocalAircraft(out local) || !local || local.disabled ||
                    cam.followingUnit!=local || OtherCamera()){
                    if(host || feed || podPicture || phase!=Phase.Idle)Stop();
                    return;
                }
                if(host!=local){Stop();host=local;}
                if(source!=cam.currentState){Finish();ResetPreview();source=cam.currentState;}
                if(phase!=Phase.Idle)Shoot(cam);
                if(lastFeed!=Time.frameCount)ShowPod(cam);
                else if(returnAt==0)returnAt=Time.unscaledTime+PreviewSeconds;
            }catch(Exception e){Fail(e);}
        }

        internal bool Paint()
        {
            if(!host || !Ready)return false;
            try{return DrawInset();}catch(Exception e){Fail(e);return false;}
        }

        void Shoot(CameraStateManager cam)
        {
            Aircraft ac=host;
            SelectLiveShot(ac);
            CheckPreview();
            float elapsed=Time.unscaledTime-started;
            if(phase==Phase.Gun) {
                if(round.impacted)Impact(round.position);
                else if(!round.active || elapsed>10){Finish();return;}
                else {
                    point=round.position;
                    if(!shown && !round.tracer)return;
                    if(round.velocity.sqrMagnitude>1)forward=round.velocity.normalized;
                }
            } else if(phase==Phase.Missile) {
                if(!missile || missile.disabled || !missile.isActiveAndEnabled || elapsed>MissileLimit){Finish();return;}
                point=missile.transform.GlobalPosition();
                forward=Vector3.Slerp(forward,missile.transform.forward,1-Mathf.Exp(-16*Time.deltaTime)).normalized;
            }
            if(phase==Phase.Idle)return;
            if(phase==Phase.Impact){
                elapsed=Time.unscaledTime-started;
                if(elapsed>=ImpactHold){Finish();return;}
            }
            var center=point.ToLocalPosition();
            if(phase==Phase.Gun){
                // Follow the rendered tracer between physics ticks if one is attached.
                if(round.tracer && (round.tracer.transform.position-center).sqrMagnitude<2500)
                    center=round.tracer.transform.position;
                else center+=round.velocity*Mathf.Clamp(Time.time-Time.fixedTime,0,Time.fixedDeltaTime);
            }
            if(phase!=Phase.Impact && (center-ac.transform.position).sqrMagnitude < (phase==Phase.Gun?2500:324))return;
            Place(cam,center,elapsed);
        }
    }
}

namespace Flightview
{
    [HarmonyPatch(typeof(BulletSim),"AddBullet")]
    internal static class TraceBullet
    {
        static void Postfix(Unit ___owner,List<BulletSim.Bullet> ___bullets)
        {
            var plugin=FlightviewPlugin.Instance;
            if(plugin && plugin.Trace!=null)plugin.Trace.Launched(___owner,___bullets);
        }
    }
    [HarmonyPatch(typeof(Missile),"StartMissile")]
    internal static class TraceMissile
    {
        static void Postfix(Missile __instance)
        {
            var plugin=FlightviewPlugin.Instance;
            if(plugin && plugin.Trace!=null)plugin.Trace.Released(__instance);
        }
    }
    [HarmonyPatch(typeof(Missile),"Detonate")]
    internal static class TraceImpact
    {
        static void Prefix(Missile __instance)
        {
            var plugin=FlightviewPlugin.Instance;
            if(plugin && plugin.Trace!=null)plugin.Trace.Explosion(__instance);
        }
    }
}
