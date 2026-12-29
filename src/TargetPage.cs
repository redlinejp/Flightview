using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class FlightviewPage
    {
        private RectTransform targetSheet;
        private bool onTargeting;
        private Action<RectTransform,TMP_FontAsset,Action<bool>> targetEditor;

        // The optional plugin draws and owns the same editor as its native tab.
        // Keep the HUD draft alive behind it, including unsaved grid changes.
        private void ShowTargeting()
        {
            var editor=FlightviewPlugin.Instance.TargetOptions;
            if(editor==null){state.text="AceTargeting is unavailable.";return;}
            if(targetSheet && targetEditor!=editor){
                UnityEngine.Object.Destroy(targetSheet.gameObject);
                targetSheet=null;
            }
            if(!targetSheet){
                targetSheet=RectNode(surface,"AceTargeting settings",0,0,1600,PageHeight);
                targetSheet.pivot=targetSheet.anchorMin=targetSheet.anchorMax=new Vector2(.5f,.5f);
                targetSheet.anchoredPosition=Vector2.zero;
                try{editor(targetSheet,Face,ReturnToLayout);targetEditor=editor;}
                catch(Exception error){
                    UnityEngine.Object.Destroy(targetSheet.gameObject);targetSheet=null;
                    state.text="Could not open AceTargeting.";
                    FlightviewPlugin.Instance.Notice(error.Message);
                    return;
                }
            }
            onTargeting=true;
            sheet.gameObject.SetActive(false);
            targetSheet.gameObject.SetActive(true);
            Fit();
        }
        private void ReturnToLayout(bool pending)
        {
            onTargeting=false;
            targetSheet.gameObject.SetActive(false);
            sheet.gameObject.SetActive(true);
            revision=-1;Refresh();Fit();
            if(pending)state.text="Return to AceTargeting to save your changes.";
        }
        private static void ShowChoice(Button button,bool selected,bool available)
        {
            var colors=button.colors;
            colors.normalColor=selected?new Color(.055f,.40f,.57f,1):Bar;
            colors.selectedColor=colors.highlightedColor=selected?new Color(.07f,.48f,.64f,1):new Color(.2f,.31f,.38f,1);
            colors.disabledColor=selected?Bar:Field;
            button.colors=colors;
            button.interactable=available;
            button.GetComponentInChildren<TMP_Text>().color=available&&selected?Color.white:Subtle;
        }
    }
}
