using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private HudMotion.WarningLamp warningBlink;
        private int presentationFrame=-1, messageFrame=-1;
        private Aircraft presentationOwner;
        private double entered;
        private float mapDelta;
        private Unit currentMark;
        private bool showWarning;
        internal bool ShowStores { get { return presentationOwner && Visible; } }

        // Run once at the camera hook. OnGUI can repaint several times in a tick.
        // Keep the same clock through pan, view changes and opening the native map.
        private void PresentationTick(Aircraft plane)
        {
            double now=Time.timeAsDouble;
            if(presentationOwner!=plane || entered>now){
                presentationOwner=plane;
                entered=now;
                presentationFrame=messageFrame=-1;
                world.Show(false);
                worldFrame=canvasFrame=-1;
                nextSample=0;
                ranges.Reset(DisplayPlan);
                warningBlink=default(HudMotion.WarningLamp);
                ResetCursors();
            }
            if(presentationFrame==Time.frameCount) return;
            presentationFrame=Time.frameCount;
            world.Show(worldAircraft==plane && worldCamera && Visible);
            StoreDisplay.Pending=!ShowStores;
            mapDelta=Time.deltaTime;
            var mode=FlightviewPlugin.Instance.Targeting;
            var station=plane.weaponManager ? plane.weaponManager.currentWeaponStation : null;
            currentMark=mode.HudPrimary(plane,station);
        }

        private sealed class Seeker
        {
            internal TargetingProvider.Acquisition Assignment;
            internal int Seen,Updated;
            internal bool Locked,Special;
        }
        private readonly Dictionary<Unit,Seeker> seekers=new Dictionary<Unit,Seeker>();
        private readonly List<Unit> finished=new List<Unit>();
        private WeaponStation cursorStation;

        private void ResetCursors()
        {
            seekers.Clear();
            readyRows.Clear();
            cursorStation=null;
        }

        // Traverse the assignments in the same order in which the game issued
        // them. Never infer a native selection from its screen position.
        private void BeginCursors(Aircraft plane)
        {
            var station=plane.weaponManager ? plane.weaponManager.currentWeaponStation : null;
            if(station!=cursorStation){
                ResetCursors();
                cursorStation=station;
            }
            var mode=FlightviewPlugin.Instance.Targeting;
            if(station!=null && mode.Owns(plane,station) && !mode.NativeMapActive){
                var slots=mode.LockSlots;
                for(int i=0;i<slots.Count;i++) RegisterCursor(slots[i].Unit,slots[i],mode.Multi);
            } else if(station!=null && station.WeaponInfo && !station.Cargo &&
                (UsesSeeker(station.WeaponInfo) || guidedGravityBomb || (station.WeaponInfo.gun &&
                   station.WeaponInfo.name!="info_ufo_shield") || station.WeaponInfo.jammer || station.WeaponInfo.name=="Laser_EW1")){
                var list=plane.weaponManager.GetTargetList();
                if(list!=null){
                    int left=list.Count>1 && UsesSeeker(station.WeaponInfo) ? station.GetAmmoLoaded() : list.Count;
                    for(int i=0;i<list.Count;i++){
                        if(!list[i] || list[i].disabled)continue;
                        // Leave map selections under the native weapon manager.
                        Seeker held;
                        if(left<=0 && (!seekers.TryGetValue(list[i],out held) ||
                            held.Assignment!=null || !held.Locked))continue;
                        --left;
                        RegisterCursor(list[i],null,list.Count>1);
                    }
                }
            }
            finished.Clear();
            foreach(var entry in seekers)
                if(entry.Value.Seen!=worldFrame)finished.Add(entry.Key);
            foreach(var unit in finished)seekers.Remove(unit);
            foreach(var c in contacts)
            {
                Seeker s;
                if(c.Friendly || c.AirToAir || !seekers.TryGetValue(c.Unit,out s))continue;
                s.Updated=worldFrame;
                s.Locked=s.Assignment!=null ? s.Assignment.Confirmed :
                    (s.Locked ? NativeHeld(plane,c) : NativeReady(plane,station,c,s.Special));
            }
        }

        private void RegisterCursor(Unit unit,TargetingProvider.Acquisition slot,bool group)
        {
            if(!unit || unit.disabled)return;
            Seeker state;
            if(!seekers.TryGetValue(unit,out state) || state.Assignment!=slot)
            {
                state=new Seeker {Assignment=slot, Updated=-1, Seen=-1};
                seekers[unit]=state;
            }
            state.Seen=worldFrame;
            state.Special=group;
        }

        private static bool NativeHeld(Aircraft plane,Contact c)
        {
            // A launch interval alone is not lock loss. An explicit loss of
            // laser designation applies only to the current reference unit.
            var station=plane.weaponManager.currentWeaponStation;
            if(WeaponCues.UsesRocketSight(station) && WeaponCues.MissileAircraft==plane &&
               WeaponCues.MissileStation==station && WeaponCues.MissileFrame==Time.frameCount &&
               WeaponCues.EvaluatedTarget==c.Unit && WeaponCues.Hint=="NOT LASED")return false;
            return c.Selected && c.Unit && !c.Unit.disabled && plane.weaponManager.CheckIsTarget(c.Unit);
        }

        private static bool NativeReady(Aircraft plane,WeaponStation station,Contact contact,bool group)
        {
            if(!contact.Selected)return false;
            bool evaluated=WeaponCues.EvaluatedTarget==contact.Unit;
            if(!CurrentMissile(plane,station))
            {
                // The EW assist has one native reference even in a map group.
                return evaluated && station!=null && station.WeaponInfo && station.WeaponInfo.name=="Laser_EW1" &&
                    WeaponCues.MissileStation==station && WeaponCues.MissileAircraft==plane &&
                    Time.frameCount-WeaponCues.MissileFrame<=1 && WeaponCues.Hint=="SHOOT" &&
                    WeaponCues.LaunchEnvelope && station.Ready() && !station.SafetyIsOn(plane);
            }
            bool impossible=evaluated && (WeaponCues.Hint=="NOT LASED" || WeaponCues.Hint=="OUT OF ARC");
            return !impossible && (group ? WeaponCues.GroupEnvelope : evaluated) &&
                WeaponCues.LaunchEnvelope && station.Ready() && !station.SafetyIsOn(plane);
        }
    }
}
