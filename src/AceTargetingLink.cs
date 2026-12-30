using System;
using System.Collections.Generic;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        // Read-only contact state and menu contributions. The
        // selector polls its own inputs regardless of instrument visibility.
        public IDictionary<string,Delegate> ConnectAceTargetingV2(IDictionary<string,Delegate> api)
        {
            if(!this || Instance!=this || TargetOptions!=null || Instruments==null)
                throw new InvalidOperationException("Flightview cannot accept another selector.");
            var native=Targeting;
            var peer=new AceTargetingLink(api);
            var menu=(Action<UnityEngine.RectTransform,TMPro.TMP_FontAsset,Action<bool>>)api["Menu"];
            var callbacks=new Dictionary<string,Delegate>{
                {"Running",new Func<bool>(()=>this && isActiveAndEnabled && Targeting==peer && Instance==this)},
                {"Visible",new Func<bool>(()=>OwnsHud)},
                // Older V2 companions require these keys. Neither can take over Select.
                {"Following",new Func<bool>(()=>false)},
                {"Follow",new Func<bool>(()=>false)},
                {"Disconnect",new Action(()=>{
                    if(Targeting==peer){
                        Targeting=native;targetControls=null;
                    }
                    if(TargetOptions==menu)TargetOptions=null;
                })}
            };
            callbacks.Add("Controls",ConnectControlPageV1("AceTargeting",()=>Targeting==peer,
                (Action<UnityEngine.RectTransform,TMPro.TMP_FontAsset,Action<bool>>)api["Controls"]));
            Targeting=peer;
            TargetOptions=menu;
            return callbacks;
        }
    }

    internal sealed class AceTargetingLink : TargetingProvider
    {
        private readonly Func<bool> enabled,multi,map;
        private readonly Func<Aircraft,WeaponStation,bool> owns;
        private readonly Func<List<Unit>,string> status;
        private readonly Func<WeaponManager,Unit,bool,bool> show;
        private readonly Func<Unit,bool> locked;
        private readonly Func<IEnumerable<Building>> buildings;
        private readonly Func<Aircraft,WeaponStation,Unit> primary;
        private readonly Action<Action<object,Unit,bool>> visit;
        private readonly Action<object,Unit,bool> append;
        private readonly List<Acquisition> list=new List<Acquisition>();
        private Dictionary<object,Acquisition> oldSlots=new Dictionary<object,Acquisition>();
        private Dictionary<object,Acquisition> next=new Dictionary<object,Acquisition>();

        internal AceTargetingLink(IDictionary<string,Delegate> api)
        {
            enabled=(Func<bool>)api["Enabled"];
            multi=(Func<bool>)api["Multi"];
            map=(Func<bool>)api["Map"];
            owns=(Func<Aircraft,WeaponStation,bool>)api["Owns"];
            status=(Func<List<Unit>,string>)api["Status"];
            show=(Func<WeaponManager,Unit,bool,bool>)api["Show"];
            locked=(Func<Unit,bool>)api["Lock"];
            buildings=(Func<IEnumerable<Building>>)api["Buildings"];
            visit=(Action<Action<object,Unit,bool>>)api["Slots"];
            primary=(Func<Aircraft,WeaponStation,Unit>)api["Primary"];
            append=Append;
        }

        internal override bool Enabled { get {return enabled();} }
        internal override bool Multi { get {return multi();} }
        internal override bool NativeMapActive { get {return map();} }
        internal override bool Owns(Aircraft p,WeaponStation w){return owns(p,w);}
        internal override string Status(List<Unit> ready){return status(ready);}
        internal override bool ShowSelected(WeaponManager w,Unit u,bool selected){return show(w,u,selected);}
        internal override bool ConfirmedLock(Unit target){return locked(target);}
        internal override IEnumerable<Building> SelectedBuildings {get{return buildings()??base.SelectedBuildings;}}
        internal override Unit HudPrimary(Aircraft p,WeaponStation w){return primary(p,w);}

        // Keep each lock's identity when the order changes. Reusing a row by
        // index would transfer its confirmation to a different contact.
        private void Append(object key,Unit unit,bool confirmed)
        {
            Acquisition slot;
            if(!oldSlots.TryGetValue(key,out slot))slot=new Acquisition{Unit=unit};
            slot.Confirmed=confirmed;
            next.Add(key,slot);
            list.Add(slot);
        }
        internal override IReadOnlyList<Acquisition> LockSlots
        {
            get{
                list.Clear();
                next.Clear();
                visit(append);
                var swap=oldSlots;oldSlots=next;next=swap;
                next.Clear();
                return list;
            }
        }
        internal override void Reset(){oldSlots.Clear();next.Clear();list.Clear();}
    }
}
