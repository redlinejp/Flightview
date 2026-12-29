using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Flightview
{
    internal sealed partial class FlightviewPage
    {
        private RectTransform controlSheet;
        private bool onControls;
        private ShortcutEditor shortcuts;
        private readonly Button[] slots=new Button[FlightShortcuts.Count*2], clear=new Button[FlightShortcuts.Count*2];
        private readonly TMP_Text[] bindings=new TMP_Text[FlightShortcuts.Count*2];
        private Button saveInputs,revertInputs,defaultInputs,backToLayout;
        private TMP_Text inputStatus,changeState;
        private readonly TMP_Text[] inputHints=new TMP_Text[FlightShortcuts.Count];
        private int unlockedFrame=-1;

        private void ShowControls()
        {
            if(!controlSheet)
            {
                shortcuts=new ShortcutEditor(FlightviewPlugin.Instance.Shortcuts);
                controlSheet=RectNode(surface,"Flightview controls",0,0,1600,PageHeight);
                controlSheet.pivot=controlSheet.anchorMin=controlSheet.anchorMax=new Vector2(.5f,.5f);
                controlSheet.anchoredPosition=Vector2.zero;
                var layout=sheet;
                try {sheet=controlSheet;BuildControlSheet();}
                finally {sheet=layout;}
            }
            onControls=true;
            sheet.gameObject.SetActive(false);controlSheet.gameObject.SetActive(true);
            SyncInputs();Fit();
        }
        private void ShowLayout()
        {
            onControls=false;
            controlSheet.gameObject.SetActive(false);sheet.gameObject.SetActive(true);
            Refresh();Fit();
            if(shortcuts.Dirty)state.text="Unsaved controls. Return to Controls to save them.";
        }
        private void BuildControlSheet()
        {
            Paint(sheet,Field,true);
            Label(sheet,"Flightview    /    Controls",28,17,540,55,32);
            backToLayout=Action("HUD layout",1371,20,201,50,ShowLayout);
            Label(sheet,"Keyboard and controller slots work together. Game actions stay assigned in Nuclear Option.",28,77,1544,45,23).color=Subtle;
            Label(sheet,"Action",36,138,287,40,23).color=Accent;
            Label(sheet,"Keyboard or mouse",345,138,385,40,23).color=Accent;
            Label(sheet,"Controller or joystick",750,138,460,40,23).color=Accent;
            Label(sheet,"Existing control or mode",1234,138,340,40,23).color=Accent;
            for(int i=0;i<FlightShortcuts.Count;i++){
                int index=i;
                float y=188+68*i;
                Label(sheet,FlightShortcuts.Titles[i],36,y,298,54,25);
                inputHints[i]=Label(sheet,FlightShortcuts.Also[i],1234,y,340,54,23);
                inputHints[i].color=Subtle;
                for(int side=0;side<2;side++){
                    bool stick=side==1;float x=stick?750:345,w=stick?359:292;
                    string id=(stick?"Stick ":"Keys ")+i;
                    var cell=Action(id,x,y,w,54,()=>{
                        shortcuts.Begin(index,stick,Time.frameCount,Time.unscaledTime);SyncInputs();
                    });
                    slots[i*2+side]=cell;
                    bindings[i*2+side]=cell.GetComponentInChildren<TMP_Text>();
                    var remove=Action("Clear "+id,x+w+7,y,86,54,()=>{shortcuts.Clear(index,stick);SyncInputs();});
                    clear[i*2+side]=remove;
                    remove.GetComponentInChildren<TMP_Text>().text="Clear";
                }
            }
            Paint(RectNode(sheet,"Input feedback",28,813,1544,61),Cloth);
            inputStatus=Label(sheet,"",44,813,1512,61,24);
            changeState=Label(sheet,"",30,890,810,56,23);
            defaultInputs=Action("Reset controls",881,890,220,56,()=>{shortcuts.Defaults();SyncInputs();});
            revertInputs=Action("Revert controls",1113,890,220,56,()=>{shortcuts.Revert();SyncInputs();});
            saveInputs=Action("Save controls",1345,890,227,56,SaveControls,true);
        }

        private void SaveControls()
        {
            try{shortcuts.Save();SyncInputs();}
            catch(System.Exception e){
                inputStatus.text="Could not save the controls. The previous bindings are still active.";
                FlightviewPlugin.Instance.Notice(e.Message);
            }
        }

        private void SyncInputs()
        {
            bool free=shortcuts.Listening<0 && unlockedFrame<0;
            bool dirty=shortcuts.Dirty;
            for(int i=0;i<FlightShortcuts.Count;i++){
                var item=shortcuts.Items[i];
                var options=FlightviewPlugin.Instance.TargetOptions;
                bool targeting=i==(int)Command.Select || i==(int)Command.Follow || i==(int)Command.Multi;
                inputHints[i].text=!targeting || (options!=null && FlightviewPlugin.Instance.Targeting.Enabled)?FlightShortcuts.Also[i]:
                    options==null?"Requires AceTargeting":"Targeting is native";
                for(int j=0;j<=1;j++){
                    bool listening=shortcuts.Listening==i && shortcuts.Stick==(j==1);
                    bool bound=j==1?item.Button!=null:item.Keyboard.MainKey!=KeyCode.None;
                    slots[i*2+j].interactable=free;
                    clear[i*2+j].interactable=free && bound;
                    var text=bindings[i*2+j];
                    text.text=listening?"Listening…":j==0?ShortcutEditor.Caption(item.Keyboard):
                        item.Button==null?"Unbound":item.Button.Caption;
                    text.color=listening?Accent:bound?Color.white:Subtle;
                }
            }
            backToLayout.interactable=defaultInputs.interactable=free;
            revertInputs.interactable=saveInputs.interactable=free && dirty;
            inputStatus.text=shortcuts.Status;
            inputStatus.color=shortcuts.Warning?new Color(1f,.8f,.31f,1):Accent;
            changeState.text=dirty?"Unsaved controls. Save before leaving Options.":"Changes apply to all aircraft.";
            changeState.color=Subtle;
        }
        private void LateUpdate()
        {
            if(!onControls || shortcuts==null)return;
            if(shortcuts.Listening>=0){
                shortcuts.Poll(Time.frameCount,Time.unscaledTime);
                // Keep click/submit disabled through the frame that chose a button.
                if(shortcuts.Listening<0){unlockedFrame=Time.frameCount+1;SyncInputs();}
            }else if(unlockedFrame>=0 && Time.frameCount>=unlockedFrame){
                unlockedFrame=-1;SyncInputs();
            }
        }
        private void OnDisable()
        {
            if(shortcuts!=null && shortcuts.Listening>=0){shortcuts.Cancel();unlockedFrame=-1;SyncInputs();}
        }
    }
}
