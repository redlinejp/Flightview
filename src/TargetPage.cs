using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class FlightviewPage
    {
        // Previous companions provided complete pages, not draft callbacks.
        // Give those releases their old entry points only when needed.
        private void LegacyLinks(FlightviewPlugin mod)
        {
            if(!mod.LegacyCamera && !mod.LegacyTargeting)return;
            var root=(RectTransform)hub.transform;
            if(mod.LegacyCamera){
                root.gameObject.name="Layout editor";
                // The legacy camera installs its own button at this position.
                MenuKit.Button(root,Face,"TracerCam","TracerCam",1330,15,240,61,()=>{
                    Session.ToggleTrace();Refresh();
                });
            }
            if(mod.LegacyTargeting){
                RectTransform editor=null;
                MenuKit.Button(root,Face,"Targeting","AceTargeting",mod.LegacyCamera?1080:1330,15,240,61,()=>{
                    if(mod.TargetOptions==null)return;
                    if(!editor){
                        editor=MenuKit.Node(transform,"AceTargeting settings",0,0,1600,974);
                        editor.anchorMin=editor.anchorMax=editor.pivot=new Vector2(.5f,.5f);
                        editor.anchoredPosition=Vector2.zero;
                        mod.TargetOptions(editor,Face,dirty=>{
                            editor.gameObject.SetActive(false);
                            root.gameObject.SetActive(true);hub.Fit();
                        });
                    }
                    editor.localScale=root.localScale;
                    root.gameObject.SetActive(false);editor.gameObject.SetActive(true);
                });
            }
        }
    }
}
