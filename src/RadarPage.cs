using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class FlightviewPage
    {
        private MenuSection radar;
        private ScopePlan draftScope;
        private ScopeSettings scope;
        private bool regional,syncRadar;
        private Button compactChoice,regionalChoice,stockIcons,flightIcons;
        private readonly TMP_Text[] rangeText=new TMP_Text[4];
        private readonly Slider[] rangeSlider=new Slider[4];
        private readonly Button[] lessRange=new Button[4],moreRange=new Button[4],samples=new Button[3];
        private TMP_Text rangeName,rangeInfo,rangeReadout,delayInfo,scaleText;
        private RectTransform scopeView,scaleLine;
        private ScopeRange demo;
        private ScopeScale scale;
        private int sample=2;
        private float lastTick,contactRange,rangeWidth;
        private bool waiting;
        private ZoomStops Stops {get{return regional?draftScope.Region:draftScope.Radar;}}

        private void BuildRadarSheet(MenuSection page)
        {
            radar=page;
            scope=FlightviewPlugin.Instance.ScopeOptions;
            draftScope=scope.Current;
            page.Bind(()=>!draftScope.SameRadar(scope.Current),()=>scope.Save(draftScope),
                ()=>{draftScope=scope.Current;example.PreviewPlan=draftScope;},
                ()=>draftScope=ScopePlan.Defaults.WithFeedback(draftScope.AlternateEnemyColors,draftScope.Effect),SyncRadar);
            page.Panel("Test flight",28,0,731,778);
            rangeName=page.Text("",56,11,330,53,28,MenuKit.Accent);
            rangeReadout=page.Text("",388,11,341,53,26,Color.white,TextAlignmentOptions.Right);
            scopeView=MenuKit.Node(page.Root,"Range display",143,74,500,500);
            MenuKit.Paint(scopeView,MenuKit.Ink);
            scaleLine=MenuKit.Bar(page.Root,"Distance scale",143,601,120,4,MenuKit.Accent).rectTransform;
            scaleText=page.Text("",301,582,182,42,24,MenuKit.Muted);
            delayInfo=page.Text("",430,581,260,44,24,MenuKit.Accent,TextAlignmentOptions.Right);
            page.Text("Move the sample contact",53,632,680,52,24,MenuKit.Muted,TextAlignmentOptions.Center);
            var modes=new[]{"Near","Middle","Far"};
            for(int i=0;i<3;i++){
                int index=i;
                samples[i]=page.Button("Test "+modes[i],modes[i],56+228*i,691,216,60,()=>{sample=index;ChangeContact();});
            }
            compactChoice=page.Button("Edit radar","Radar",784,0,389,59,()=>SetRegion(false));
            regionalChoice=page.Button("Edit map","Regional map",1184,0,388,59,()=>SetRegion(true));
            page.Panel("Zoom ranges",784,75,788,445);
            page.Text("Auto-zoom ranges",811,79,291,39,27,MenuKit.Accent);
            rangeInfo=page.Text("",1105,79,437,39,23,MenuKit.Muted,TextAlignmentOptions.Right);
            string[] names={"Near","Middle","Far","Wait before zooming in"};
            for(int row=0;row<4;row++){
                int index=row;
                string id=row==3?"Zoom-in delay":names[row];
                int y=120+row*99;
                page.Text(names[row],811,y,345,40,25,Color.white);
                rangeText[row]=page.Text("",1156,y,386,40,26,MenuKit.Accent,TextAlignmentOptions.Right);
                lessRange[row]=page.Button(id+" down","-",811,y+41,62,50,()=>StepRange(index,-1));
                moreRange[row]=page.Button(id+" up","+",1480,y+41,62,50,()=>StepRange(index,1));
                var slider=rangeSlider[row]=MenuKit.Track(page.Root,id,890,y+42,573);
                slider.wholeNumbers=true;
                slider.onValueChanged.AddListener(v=>{
                    if(syncRadar)return;
                    draftScope=draftScope.With(regional,index,Mathf.RoundToInt(v));SyncRadar();
                });
            }
            page.Panel("Contact settings",784,536,788,242);
            page.Text("Contact icons",811,554,250,60,28,MenuKit.Accent);
            stockIcons=page.Button("Native icons","Nuclear Option",1070,554,242,60,()=>ChooseIcons(true));
            flightIcons=page.Button("Flightview icons","Flightview",1324,554,219,60,()=>ChooseIcons(false));
            page.Text("Applies to radar and both maps.\nThe full map always shows the entire area.",811,628,725,82,26,MenuKit.Muted);
            page.Text("Set colors and lock effects under Targeting.",811,716,725,44,26,MenuKit.Muted);
            demo.Reset(draftScope);
            example.PreviewPlan=draftScope;
        }
        private void SetRegion(bool map)
        {
            if(regional==map)return;
            regional=map;sample=2;demo.Reset(draftScope);SyncRadar();
        }
        private void ChooseIcons(bool native)
        {
            draftScope=new ScopePlan(draftScope.Radar,draftScope.Region,native,draftScope.AlternateEnemyColors,draftScope.Effect);SyncRadar();
        }
        private void StepRange(int index,int direction)
        {
            draftScope=draftScope.With(regional,index,Stops.Value(index)+direction);
            SyncRadar();
        }
        private void SyncRadar()
        {
            syncRadar=true;
            try{
                var stops=Stops;
                for(int i=0;i<4;i++){
                    int value=stops.Value(i),min=stops.Min(i),max=stops.Max(i,regional);
                    var s=rangeSlider[i];
                    s.minValue=min;s.maxValue=Math.Max(min+1,max);
                    s.SetValueWithoutNotify(value);s.interactable=max>min;
                    lessRange[i].interactable=value>min;moreRange[i].interactable=value<max;
                    rangeText[i].text=i==3?(value==0?"Immediate":(value/10f).ToString("0.0",CultureInfo.InvariantCulture)+" s"):
                        Number(value*.5f)+" km     /     "+Number(value*500f/1852)+" nm";
                }
                MenuKit.Choose(stockIcons,draftScope.NativeIcons);
                MenuKit.Choose(flightIcons,!draftScope.NativeIcons);
                MenuKit.Choose(compactChoice,!regional);
                MenuKit.Choose(regionalChoice,regional);
                rangeName.text=regional?"North up":"Heading up";
                rangeInfo.text="Range from center to edge";
                example.PreviewPlan=draftScope;
                ChangeContact();radar.Changed();
            }finally{syncRadar=false;}
        }

        // Drive the same zoom bands and hold timers as a sortie, using only a
        // fictional marked contact. The map also has a close-range radar track.
        private void ChangeContact()
        {
            var s=Stops;
            contactRange=sample==0?s.Near*.64f:sample==1?(s.Near+s.Middle)*.47f:(s.Middle+s.Far)*.47f;
            for(int i=0;i<3;i++)MenuKit.Choose(samples[i],i==sample);
            lastTick=Time.unscaledTime;
            AdvancePreview(.0001f);
        }
        private void Update()
        {
            if(!hub || hub.ActiveTab!="Radar" || !hub.PreviewVisible)return;
            float now=Time.unscaledTime;
            if(now>lastTick)AdvancePreview(Mathf.Min(.25f,now-lastTick));
            lastTick=now;
        }
        private void AdvancePreview(float dt)
        {
            var demand=new ScopeDemand(draftScope);
            if(regional){
                demand.Track(0,10,0,10,true,false,false);
                demand.Objective(contactRange,0);
            }else demand.Track(contactRange,0,contactRange,0,true,false,false);
            demo.Advance(demand,dt);
            var width=regional?demo.Region:demo.Radar;
            var desired=regional?demand.Region:demand.Radar;
            var step=regional?demo.RegionStep:demo.RadarStep;
            bool hold=step>desired;
            bool update=hold || hold!=waiting || width!=rangeWidth;
            waiting=hold;rangeWidth=width;
            if(!update)return;
            scale.Set(250f/width,500,true);
            scaleLine.sizeDelta=new Vector2(scale.Width,4);
            scaleText.text=scale.Label;
            rangeReadout.text=Number(width/1000)+" km to edge";
            delayInfo.text=hold?"Zoom in   "+demo.Remaining(regional).ToString("0.0",CultureInfo.InvariantCulture)+" s":
                width>step?"Zooming in":width<step?"Zooming out":"";
        }
        private void PaintScopePreview()
        {
            if(rangeWidth>0)example.DrawRange(ScreenRect(scopeView),regional,rangeWidth,contactRange,Time.unscaledTime);
        }
    }
}
