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
        }
        private ControlsLink cameraControls,targetControls;
        private Func<bool,int> targetButtons;
        private int targetPress;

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

        private string InputHint(int row)
        {
            var cmd=(Command)row;
            bool alternate=cmd==Command.Select || cmd==Command.Multi;
            if(alternate && targetButtons!=null)return null;
            if(alternate || cmd==Command.Follow){
                if(TargetOptions==null)return null;
                if(!Targeting.Enabled)return "Assisted mode only";
            }
            return FlightShortcuts.Also[row];
        }
        private void SampleControls(bool active)
        {
            Shortcuts.Sample(active,Time.frameCount);
            targetPress=targetButtons==null?
                ((Shortcuts.Pressed(Command.Select)?1:0) | (Shortcuts.Pressed(Command.Multi)?2:0)):
                targetButtons(active && Targeting.Enabled);
        }
    }

    internal sealed partial class FlightviewPage
    {
        private bool onControls;
        private Button controlsButton;
        private void ShowControls()
        {
            if(onControls)return;
            FlightviewPlugin.Instance.OpenControls(sheet,Face,controlsButton,"Flightview",()=>{
                onControls=false;
                Refresh();Fit();
            });
            onControls=true;
        }
    }
}
