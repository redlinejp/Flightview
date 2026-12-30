using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        private sealed class ControlsLink
        {
            internal Func<bool> Active;
            internal Action<RectTransform,TMP_FontAsset,Action<bool>> Build;
            internal Action<RectTransform,TMP_FontAsset,IDictionary<string,Delegate>> Settings,Bindings;
        }
        private ControlsLink cameraControls,targetControls;

        // Bind only framework delegates. Each companion still owns its settings,
        // button capture, persistence and all interpretation of pilot actions.
        public Action<RectTransform,TMP_FontAsset,Button,Action> ConnectControlPageV1(string name,Func<bool> active,
            Action<RectTransform,TMP_FontAsset,Action<bool>> build)
        {
            if(!this || Instance!=this || Shortcuts==null || active==null || build==null)
                throw new InvalidOperationException("Controls unavailable.");
            var link=new ControlsLink{Active=active,Build=build};
            if(name=="TracerCam")cameraControls=link;
            else if(name=="AceTargeting")targetControls=link;
            else throw new ArgumentException("Unknown controls page.");
            return (parent,face,sender,closed)=>OpenControls(parent,face,sender,name,closed);
        }

        internal void OpenControls(RectTransform parent,TMP_FontAsset face,Button sender,string page,Action closed)
        {
            var pages=new Dictionary<string,Action<RectTransform,TMP_FontAsset,Action<bool>>>();
            pages.Add("Flightview",(r,f,lockPage)=>ControlSheet.Build(r,f,lockPage,Shortcuts));
            if(targetControls!=null && targetControls.Active())pages.Add("AceTargeting",targetControls.Build);
            if(cameraControls!=null && cameraControls.Active())pages.Add("TracerCam",cameraControls.Build);
            ControlSheet.Open(parent,face,sender,"Flightview",pages.ContainsKey(page)?page:"Flightview",pages,closed);
        }

        private void SampleControls(bool active)
        {
            Shortcuts.Sample(active,Time.frameCount);
        }

        // Register alongside V1 so input arbitration also works across upgrades.
        public bool ConnectSettingsV2(string name,
            Action<RectTransform,TMP_FontAsset,IDictionary<string,Delegate>> settings,
            Action<RectTransform,TMP_FontAsset,IDictionary<string,Delegate>> bindings)
        {
            var link=name=="TracerCam"?cameraControls:name=="AceTargeting"?targetControls:null;
            if(link==null || settings==null || bindings==null)return false;
            link.Settings=settings;link.Bindings=bindings;
            return true;
        }
        private static bool Active(ControlsLink link){return link!=null && link.Active();}
        internal MenuSection Populate(OptionsHub host,Action<IDictionary<string,Delegate>> placement)
        {
            bool ace=Active(targetControls),camera=Active(cameraControls);
            if(ace && targetControls.Settings!=null)
                host.Contribute("Targeting",null,targetControls.Settings,detail:"Multi-lock missiles");
            var feedback=host.Add("Targeting",null,"Colors and lock effects");
            if(camera && cameraControls.Settings!=null)
                host.Contribute("TracerCam",null,cameraControls.Settings,placement);
            host.Controls(Shortcuts);
            if(ace && targetControls.Bindings!=null)
                host.Contribute("Controls","AceTargeting",targetControls.Bindings);
            if(camera && cameraControls.Bindings!=null)
                host.Contribute("Controls","TracerCam",cameraControls.Bindings);
            return feedback;
        }
        internal bool HasTracerCam {get{return Active(cameraControls) || (Trace!=null && Trace.Available);}}
        internal bool LegacyCamera {get{return Active(cameraControls) && cameraControls.Settings==null;}}
        internal bool LegacyTargeting {get{return TargetOptions!=null && (!Active(targetControls) || targetControls.Settings==null);}}
    }
}
