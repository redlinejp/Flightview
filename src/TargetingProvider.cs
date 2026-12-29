using System.Collections.Generic;

namespace Flightview
{
    // A passive view over Nuclear Option. Only a separately installed provider
    // can take ownership. The HUD has no reference to a companion assembly.
    internal partial class TargetingProvider
    {
        internal sealed class Acquisition
        {
            internal Unit Unit {get;set;}
            internal bool Confirmed {get;set;}
        }

        private static readonly Acquisition[] NoLocks=new Acquisition[0];
        private static readonly Building[] NoBuildings=new Building[0];
        internal virtual bool Enabled {get{return false;}}
        internal virtual bool Multi {get{return false;}}
        internal virtual bool NativeMapActive {get{return false;}}
        internal virtual bool Owns(Aircraft plane,WeaponStation station){return false;}
        internal virtual bool Cycle(){return false;}
        internal virtual void ToggleMulti(){}
        internal virtual void Tick(bool force=false){}
        internal virtual void Reset(){}
        internal virtual string Status(List<Unit> ready){return null;}
        internal virtual bool ShowSelected(WeaponManager manager,Unit unit,bool selected){return selected;}
        internal virtual bool ConfirmedLock(Unit target){return false;}
        internal virtual IEnumerable<Building> SelectedBuildings {get{return NoBuildings;}}
        internal virtual IReadOnlyList<Acquisition> LockSlots {get{return NoLocks;}}
        internal virtual Unit HudPrimary(Aircraft plane,WeaponStation current)
        {
            return FlightHudOverlay.Selected(plane);
        }
    }
}
