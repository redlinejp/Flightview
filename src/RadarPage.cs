using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class FlightviewPage
    {
        private RectTransform radarSheet;
        private bool onRadar,syncRadar;
        private ScopePlan draftScope;
        private ScopeSettings scope;
        private Button saveRadar,revertRadar,resetRadar;
        private TMP_Text radarStatus;
        private Button stockIcons,flightIcons;
        private readonly TMP_Text[] rangeText=new TMP_Text[8];
        private readonly Slider[] rangeSlider=new Slider[8];
        private readonly Button[] lessRange=new Button[8],moreRange=new Button[8];

        private void ShowRadar()
        {
            if(!radarSheet)
            {
                scope=FlightviewPlugin.Instance.ScopeOptions;
                draftScope=scope.Current;
                radarSheet=RectNode(surface,"Radar settings",0,0,1600,PageHeight);
                radarSheet.pivot=radarSheet.anchorMin=radarSheet.anchorMax=new Vector2(.5f,.5f);
                radarSheet.anchoredPosition=Vector2.zero;
                var layout=sheet;
                try {sheet=radarSheet;BuildRadarSheet();}
                finally {sheet=layout;}
            }
            onRadar=true;
            sheet.gameObject.SetActive(false);
            radarSheet.gameObject.SetActive(true);
            SyncRadar();Fit();
        }

        private void BuildRadarSheet()
        {
            Paint(sheet,Field,true);
            Label(sheet,"Flightview    /    Radar and maps",28,17,940,55,32);
            Action("Back from radar",1371,20,201,50,()=>{
                onRadar=false;
                radarSheet.gameObject.SetActive(false);
                sheet.gameObject.SetActive(true);
                revision=-1;Refresh();Fit();
                if(!draftScope.Same(scope.Current))state.text="Unsaved ranges or icons. Return to Radar and maps to save.";
            }).GetComponentInChildren<TMP_Text>().text="HUD layout";
            Label(sheet,"Ranges measure from the center to either side. Both views zoom out immediately and wait before zooming in.",28,78,1544,42,24).color=Subtle;
            BuildRanges(false,28,"Radar","Heading up     /     Tracks your selections and nearby threats");
            BuildRanges(true,812,"Regional map","North up     /     Includes mission objectives");
            Paint(RectNode(sheet,"Contact settings",28,712,1544,124),Cloth);
            Label(sheet,"Contact icons",56,726,418,46,27);
            Label(sheet,"All three views use these symbols. The full map stays fully zoomed out.",56,773,840,45,23).color=Subtle;
            stockIcons=Action("Native icons",928,742,300,64,()=>ChooseIcons(true));
            stockIcons.GetComponentInChildren<TMP_Text>().text="Nuclear Option";
            flightIcons=Action("Flightview icons",1240,742,300,64,()=>ChooseIcons(false));
            flightIcons.GetComponentInChildren<TMP_Text>().text="Flightview";
            radarStatus=Label(sheet,"",28,878,813,62,24);
            resetRadar=Action("Reset radar",861,880,220,60,()=>{draftScope=ScopePlan.Defaults;SyncRadar();});
            resetRadar.GetComponentInChildren<TMP_Text>().text="Use defaults";
            revertRadar=Action("Revert radar",1093,880,210,60,()=>{draftScope=scope.Current;SyncRadar();});
            revertRadar.GetComponentInChildren<TMP_Text>().text="Revert";
            saveRadar=Action("Save radar",1315,880,257,60,()=>{
                try {scope.Save(draftScope);SyncRadar();radarStatus.text="Ranges and icons saved.";}
                catch(Exception e){radarStatus.text="Could not save. Your edits are still here.";FlightviewPlugin.Instance.Notice(e.Message);}
            },true);
            saveRadar.GetComponentInChildren<TMP_Text>().text="Save changes";
        }

        private void BuildRanges(bool map,float x,string title,string note)
        {
            Paint(RectNode(sheet,title+" panel",x,145,760,541),Cloth);
            Label(sheet,title,x+28,163,689,46,30).color=Accent;
            Label(sheet,note,x+28,212,702,38,22).color=Subtle;
            string[] names={"Near","Middle","Far","Zoom-in delay"};
            for(int row=0;row<4;row++)
            {
                int index=(map?4:0)+row;
                int y=265+row*101;
                Label(sheet,names[row],x+28,y,298,39,24);
                rangeText[index]=Label(sheet,"",x+310,y,422,39,25,TextAlignmentOptions.Right);
                rangeText[index].color=Accent;
                string id=title+" "+names[row];
                lessRange[index]=Action(id+" down",x+28,y+43,65,47,()=>StepRange(index,-1));
                moreRange[index]=Action(id+" up",x+667,y+43,65,47,()=>StepRange(index,1));
                lessRange[index].GetComponentInChildren<TMP_Text>().text="-";
                moreRange[index].GetComponentInChildren<TMP_Text>().text="+";
                var slider=rangeSlider[index]=TrackSlider(id,x+109,y+45,542);
                slider.wholeNumbers=true;
                slider.onValueChanged.AddListener(v=>{
                    if(syncRadar)return;
                    draftScope=draftScope.With(index>=4,index%4,Mathf.RoundToInt(v));
                    SyncRadar();
                });
            }
        }

        private void ChooseIcons(bool native)
        {
            draftScope=new ScopePlan(draftScope.Radar,draftScope.Region,native);
            SyncRadar();
        }
        private void StepRange(int index,int direction)
        {
            var stops=index>=4?draftScope.Region:draftScope.Radar;
            draftScope=draftScope.With(index>=4,index%4,stops.Value(index%4)+direction);
            SyncRadar();
        }
        private void SyncRadar()
        {
            syncRadar=true;
            try
            {
                for(int i=0;i<8;i++)
                {
                    bool map=i>=4;
                    var stops=map?draftScope.Region:draftScope.Radar;
                    int row=i%4, value=stops.Value(row), min=stops.Min(row), max=stops.Max(row,map);
                    var s=rangeSlider[i];
                    s.minValue=min;s.maxValue=Math.Max(min+1,max);s.value=value;
                    s.interactable=max>min;
                    lessRange[i].interactable=value>min;
                    moreRange[i].interactable=value<max;
                    rangeText[i].text=row==3 ?
                        (value==0?"Immediate":(value/10f).ToString("0.0",CultureInfo.InvariantCulture)+" s") :
                        Number(value*.5f)+" km      /      "+(value*500f/1852).ToString("0.00",CultureInfo.InvariantCulture)+" nm";
                }
                ShowChoice(stockIcons,draftScope.NativeIcons,true);
                ShowChoice(flightIcons,!draftScope.NativeIcons,true);
                bool dirty=!draftScope.Same(scope.Current);
                saveRadar.interactable=revertRadar.interactable=dirty;
                resetRadar.interactable=!draftScope.Same(ScopePlan.Defaults);
                radarStatus.text=dirty?"Unsaved changes. Save before leaving Options.":"Adjust in steps of 0.5 km or 0.1 s.";
                radarStatus.color=dirty?Accent:Subtle;
            }
            finally{syncRadar=false;}
        }
    }
}
