using System;
using System.Globalization;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Flightview
{
    [HarmonyPatch(typeof(SettingsMenu),"Start")]
    internal static class FlightviewOptions
    {
        // Options can be opened during an unpaused multiplayer sortie. Do
        // not rely on the simulation clock to establish menu ownership.
        private static SettingsMenu current;
        internal static bool Active {get{return current && current.isActiveAndEnabled;}}
        [HarmonyPriority(Priority.First)]
        private static void Postfix(SettingsMenu __instance)
        {
            if(!__instance || !FlightviewPlugin.Instance || !FlightviewPlugin.Instance.isActiveAndEnabled)return;
            current=__instance;
            SettingsMenuButton reference=null;
            foreach(var button in __instance.GetComponentsInChildren<SettingsMenuButton>(true)){
                if(button.name=="FlightviewTab")return;
                if(button.MenuPrefab && button.MenuPrefab.GetComponent<HUDSettings>())reference=button;
            }
            if(!reference){FlightviewPlugin.Instance.Notice("HUD tab unavailable in this Options menu.");return;}

            // Use the menu's own page factory, event binding, focus path and lifetime.
            // The inactive holder prevents the template from starting. OpenMenu instantiates
            // its active child, exactly as it does for the installed settings pages.
            var host=new GameObject("Flightview page template");
            host.SetActive(false);host.transform.SetParent(__instance.transform,false);
            var page=new GameObject("Flightview",typeof(RectTransform));
            page.transform.SetParent(host.transform,false);
            var rect=(RectTransform)page.transform;
            rect.anchorMin=rect.offsetMin=rect.offsetMax=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.sizeDelta=rect.anchoredPosition=Vector2.zero;
            var model=page.AddComponent<FlightviewPage>();
            var label=reference.GetComponentInChildren<TMP_Text>(true);
            model.Face=label?label.font:TMP_Settings.defaultFontAsset;
            var tabs=(RectTransform)reference.transform.parent;
            var sibling=Object.Instantiate(reference,tabs,false);
            sibling.name="FlightviewTab";
            sibling.MenuPrefab=page;
            sibling.transform.SetSiblingIndex(reference.transform.GetSiblingIndex()+1);
            var title=sibling.GetComponentInChildren<TMP_Text>(true);
            if(title)title.text="Flightview";
            var list=tabs.GetComponent<VerticalLayoutGroup>();
            if(list){
                list.childAlignment=TextAnchor.MiddleCenter;
                float height=list.padding.vertical+(tabs.childCount-1)*list.spacing;
                foreach(RectTransform child in tabs)height+=child.rect.height;
                tabs.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(tabs);
        }
    }

    internal sealed class PreviewPointer:MonoBehaviour,IPointerDownHandler,IBeginDragHandler,IDragHandler,IEndDragHandler,IPointerUpHandler,IScrollHandler
    {
        internal FlightviewPage Page;
        private Vector2 Point(PointerEventData e)
        {
            var rt=(RectTransform)transform;
            Vector2 p;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt,e.position,e.pressEventCamera,out p))
                return new Vector2(-1,-1);
            return new Vector2((p.x-rt.rect.xMin)*1920/rt.rect.width,(rt.rect.yMax-p.y)*1080/rt.rect.height);
        }
        public void OnPointerDown(PointerEventData e){
            if(e.button!=PointerEventData.InputButton.Left)return;
            Page.Session.Begin(Point(e));Page.Refresh();
        }
        public void OnBeginDrag(PointerEventData e){}
        public void OnDrag(PointerEventData e){
            if(e.button!=PointerEventData.InputButton.Left)return;
            Page.Session.Drag(Point(e));Page.Refresh();
        }
        public void OnPointerUp(PointerEventData e){Page.Session.End();}
        public void OnEndDrag(PointerEventData e){Page.Session.End();}
        public void OnScroll(PointerEventData e){
            if(e.scrollDelta.y==0)return;
            Page.Step(0,e.scrollDelta.y>0?.05f:-.05f);
        }
    }

    internal sealed class SliderGesture:MonoBehaviour,IPointerDownHandler,IPointerUpHandler,IEndDragHandler
    {
        private bool Tracking,recorded;
        internal void Record(LayoutSession session)
        {
            if(!Tracking || !recorded)session.Snapshot();
            recorded=true;
        }
        public void OnPointerDown(PointerEventData data){Tracking=true;recorded=false;}
        public void OnPointerUp(PointerEventData data){Tracking=false;}
        public void OnEndDrag(PointerEventData data){Tracking=false;}
    }

    internal sealed partial class FlightviewPage:MonoBehaviour
    {
        [SerializeField] internal TMP_FontAsset Face;
        internal LayoutSession Session;
        private readonly Vector3[] corners=new Vector3[4];
        private RectTransform preview;
        private FlightHudOverlay example;
        private Transform attitude;
        private Canvas canvas;
        private OptionsHub hub;
        private MenuSection hud;
        private int revision=-1,lastWidth,lastHeight,inspector;
        private float lastFit;
        private TMP_Text selected,position,height,heightInfo,runName,sizingNote,readingInfo,insetInfo;
        private Button pilot,chase,compact,wide,alerts,undo,video,smaller,larger,automatic,prevText,nextText;
        private readonly Slider[] sliders=new Slider[3];
        private readonly TMP_Text[] readings=new TMP_Text[3];
        private readonly Button[] nudges=new Button[4],grid=new Button[4],placements=new Button[3],headings=new Button[3];
        private readonly MenuSection[] drawers=new MenuSection[3];
        private readonly int[] snapValues={0,5,10,20};
        private static readonly Reading[] readingsToShow={Reading.Angle,Reading.Mach,Reading.G,Reading.Peak,Reading.AGL,Reading.Vertical,Reading.All};
        private static readonly string[] visibilityNames={"AOA","Mach","G","Peak G","AGL","V/S","All six"};
        private readonly Button[] visibility=new Button[readingsToShow.Length];

        private void Start(){Build();}
        private void Build()
        {
            var mod=FlightviewPlugin.Instance;
            Session=new LayoutSession(mod.Data.Layout,mod.PreviewClock);
            Session.Draft.CameraAvailable=mod.HasTracerCam;
            example=new FlightHudOverlay(mod.Data,Session.Draft,mod.Instruments);
            canvas=GetComponentInParent<Canvas>();
            attitude=new GameObject("Instrument sample attitude").transform;
            attitude.SetParent(transform,false);attitude.rotation=Quaternion.Euler(3f,0,3);
            hub=OptionsHub.Create((RectTransform)transform,Face,"Flightview");
            hud=hub.Add("HUD");
            BuildHud();
            BuildRadarSheet(hub.Add("Radar"));
            BuildLockSheet(mod.Populate(hub,LinkPlacement));
            hub.Finish((mod.LegacyCamera?250:0)+(mod.LegacyTargeting?250:0));
            LegacyLinks(mod);
        }
        private void LinkPlacement(IDictionary<string,Delegate> port)
        {
            port["OnGrid"]=(Func<bool>)(()=>Session.Draft.TraceEnabled);
            port["Frame"]=(Func<Rect,Rect>)(viewport=>Session.Draft.VideoFrame(viewport));
            port["UseGrid"]=(Action<bool>)(on=>{
                if(Session.Draft.TraceEnabled!=on){Session.ToggleTrace();Refresh();}
            });
            port["Position"]=(Action)(()=>{
                if(!Session.Draft.TraceEnabled)Session.ToggleTrace();
                Session.Selected=Region.TracerCam;
                inspector=0;hub.Open("HUD");
            });
        }
        private void BuildHud()
        {
            hud.Bind(()=>Session.Dirty,()=>Session.Commit(FlightviewPlugin.LayoutPath),
                Session.Revert,()=>Session.Restore(true),Refresh);
            hud.Text("Preview",29,0,134,54,29,MenuKit.Accent);
            pilot=hud.Button("Cockpit","Cockpit",162,0,130,54,()=>Switch(false,Session.Draft.Wide));
            chase=hud.Button("Chase","Chase",298,0,120,54,()=>Switch(true,Session.Draft.Wide));
            compact=hud.Button("Radar","Radar",442,0,114,54,()=>Switch(Session.Draft.Chase,false));
            wide=hud.Button("Map","Map",562,0,102,54,()=>Switch(Session.Draft.Chase,true));
            alerts=hud.Button("Show alerts","Show sample warnings",689,0,395,54,()=>{Session.ShowAlerts=!Session.ShowAlerts;Refresh();});
            preview=MenuKit.Node(hud.Root,"Move instruments",28,66,1056,594);
            MenuKit.Paint(preview,new Color(.076f,.136f,.188f,1),true);
            preview.gameObject.AddComponent<PreviewPointer>().Page=this;
            hud.Text("Snap to grid",28,671,188,49,24,MenuKit.Muted);
            for(int i=0;i<4;i++){
                int step=snapValues[i];
                grid[i]=hud.Button("Grid "+step,step==0?"Off":step.ToString(),220+i*83,672,76,49,()=>{Session.SetGrid(step);Refresh();});
            }
            hud.Text("HUD px",561,671,132,49,23,MenuKit.Muted);
            undo=hud.Button("Undo","Undo",918,671,166,50,()=>{Session.Undo();Refresh();});
            hud.Text("Drag to move. Scroll or drag the handle to resize.",28,733,1048,42,24,MenuKit.Muted);
            hud.Panel("Instrument inspector",1106,0,466,778);
            hud.Text("SELECTED INSTRUMENT",1126,10,420,39,24,MenuKit.Accent);
            hud.Button("<","<",1126,55,55,55,()=>{Session.Browse(-1);Refresh();});
            selected=hud.Text("",1188,53,303,58,27,Color.white,TextAlignmentOptions.Center);
            hud.Button(">",">",1497,55,55,55,()=>{Session.Browse(1);Refresh();});
            string[] titles={"Position and size","Text size","Readouts"};
            for(int i=0;i<3;i++){
                int index=i;
                headings[i]=hud.Button("Inspect "+i,titles[i],1126,124,426,55,()=>{inspector=index;Refresh();});
                drawers[i]=hud.Group(titles[i]+" details",1126,188+i*65,426,447);
            }
            BuildPosition(drawers[0]);
            BuildText(drawers[1]);
            BuildReadouts(drawers[2]);
        }
        private void Switch(bool external,bool expanded){Session.View(external,expanded);Refresh();}
        private void ScaleRow(MenuSection group,int index,int y,string name,float min,float max)
        {
            group.Text(index==1?"This instrument":name,0,y,336,38,28,MenuKit.Muted);
            readings[index]=group.Text("",338,y,88,38,28,MenuKit.Accent,TextAlignmentOptions.Right);
            // Receive pointer-down before Slider changes the value on a track click.
            SliderGesture gesture=null;
            var slider=MenuKit.Track(group.Root,name,0,y+37,426,node=>gesture=node.AddComponent<SliderGesture>());
            slider.minValue=min;slider.maxValue=max;
            slider.onValueChanged.AddListener(v=>{
                gesture.Record(Session);
                Session.Change(index,Mathf.Round(v*100)/100f);Refresh();
            });
            sliders[index]=slider;
        }
        internal void Step(int index,float increment)
        {
            if(!sliders[index].interactable)return;
            Session.Snapshot();Session.Change(index,sliders[index].value+increment);Refresh();
        }
        private void BuildPosition(MenuSection part)
        {
            position=part.Text("",0,0,426,46,27,MenuKit.Accent,TextAlignmentOptions.Center);
            string[] signs={"Left","Up","Down","Right"};
            for(int i=0;i<4;i++){
                int dx=i==0?-1:i==3?1:0,dy=i==1?-1:i==2?1:0;
                nudges[i]=part.Button(signs[i],signs[i],i*108,56,102,52,()=>{Session.Nudge(dx,dy);Refresh();});
            }
            part.Text("One HUD pixel per step.",0,113,426,39,23,MenuKit.Muted);
            ScaleRow(part,0,169,"Size",.55f,1.9f);
            sizingNote=part.Text("",0,267,426,80,24,MenuKit.Muted);
            part.Button("Reset instrument","Reset selected item",0,372,426,56,()=>{Session.Restore(false);Refresh();});
        }
        private void BuildText(MenuSection part)
        {
            ScaleRow(part,1,0,"Selected instrument text",.7f,1.6f);
            ScaleRow(part,2,92,"Global text size",.72f,1.55f);
            prevText=part.Button("Previous text","<",0,191,55,51,()=>{Session.BrowseText(-1);Refresh();});
            runName=part.Text("",62,191,302,51,24,Color.white,TextAlignmentOptions.Center);
            nextText=part.Button("Next text",">",371,191,55,51,()=>{Session.BrowseText(1);Refresh();});
            smaller=part.Button("Smaller","-",0,255,55,55,()=>{Session.AdjustHeight(-1);Refresh();});
            height=part.Text("",57,255,187,55,26,MenuKit.Accent,TextAlignmentOptions.Center);
            larger=part.Button("Larger","+",246,255,55,55,()=>{Session.AdjustHeight(1);Refresh();});
            automatic=part.Button("Automatic height","Auto",314,255,112,55,()=>{Session.AdjustHeight(0);Refresh();});
            heightInfo=part.Text("",0,329,426,95,24,MenuKit.Muted);
        }
        private void BuildReadouts(MenuSection part)
        {
            part.Text("Target list",0,0,426,34,25,MenuKit.Accent);
            var choices=new[]{"Below chat\nand kills","Fixed\nposition","Hidden"};
            for(int i=0;i<3;i++){
                var mode=(TargetPlacement)i;
                placements[i]=part.Button("Targets "+mode,choices[i],i==0?-13:i==1?165:321,35,i==0?172:i==1?150:118,70,
                    ()=>{Session.PlaceTargets(mode);Refresh();});
            }
            part.Text("All views",0,103,268,40,23,MenuKit.Muted);
            part.Text("Cockpit HUD",0,203,350,40,23,MenuKit.Muted);
            for(int i=0;i<7;i++){
                var item=readingsToShow[i];
                int x=i<=1?i*112:i==6?224:(i-2)*108;
                int w=i<=1?105:i==6?202:101;
                visibility[i]=part.Button(visibilityNames[i],visibilityNames[i],x,i<=1||i==6?144:246,w,51,
                    ()=>{Session.ToggleReading(item);Refresh();});
            }
            readingInfo=part.Text("",0,301,426,39,22,MenuKit.Muted);
            if(!Session.Draft.CameraAvailable)return;
            video=part.Button("Video placement","",0,343,426,53,()=>{Session.ToggleTrace();Refresh();});
            insetInfo=part.Text("",0,401,426,38,22,MenuKit.Muted);
        }
        private static string Number(float v){return v.ToString("0.##",CultureInfo.InvariantCulture);}
        private void RefreshHeight()
        {
            var id=Session.Selected;
            var draft=Session.Draft;
            var run=Session.Run;
            bool hasType=run.Points>0;
            float h=hasType?draft.Height(id,run.Points):0f;
            runName.text=hasType?run.Name:"No adjustable text";
            prevText.interactable=nextText.interactable=Session.Runs.Length>1;
            smaller.interactable=hasType && h>6.001f;
            larger.interactable=hasType && h<47.999f;
            automatic.interactable=hasType && draft.HasHeight(id,run.Points);
            height.text=hasType?Number(h)+" HUD px":"--";
            lastFit=1f;
            heightInfo.text=hasType?Number(h*HudLayout.OutputScale)+" screen px at full size.\nMatch sizes using HUD px.":"Global size applies to all labels.";
            lastWidth=Screen.width;lastHeight=Screen.height;
        }
        internal void Refresh()
        {
            var id=Session.Selected;
            var draft=Session.Draft;
            var pose=draft.Get(id);
            var box=draft.Box(id);bool canMove=HudLayout.Movable(id);
            MenuKit.Choose(pilot,!draft.Chase);MenuKit.Choose(chase,draft.Chase);
            MenuKit.Choose(compact,!draft.Wide);MenuKit.Choose(wide,draft.Wide);
            MenuKit.Choose(alerts,Session.ShowAlerts);
            MenuKit.Caption(alerts).text=Session.ShowAlerts?"Hide sample warnings":"Show sample warnings";
            for(int i=0;i<4;i++)MenuKit.Choose(grid[i],snapValues[i]==draft.Grid);
            for(int i=0;i<3;i++){
                MenuKit.Choose(placements[i],i==(int)draft.Targets);
                MenuKit.Choose(headings[i],i==inspector);
                MenuKit.Place((RectTransform)headings[i].transform,1126,124+i*65+(i>inspector?450:0),426,55);
                drawers[i].Root.gameObject.SetActive(i==inspector);
            }
            for(int i=0;i<6;i++)MenuKit.Choose(visibility[i],draft.Shows(readingsToShow[i]));
            MenuKit.Caption(visibility[6]).text=draft.Shows(Reading.All)?"Hide all six":"Show all six";
            readingInfo.text=draft.Chase?"Only shown in the cockpit HUD.":"Peak G appears beside G.";
            if(video){
                MenuKit.Choose(video,false);
                MenuKit.Caption(video).text=draft.TraceEnabled?"Use corner position":"Place on HUD grid";
                insetInfo.text=draft.TraceEnabled?"TracerCam is on the grid.":"TracerCam uses the corner.";
            }
            selected.text=HudLayout.Info(id).Label;
            position.text=canMove ? "X  "+Number(box.center.x)+"     Y  "+Number(box.center.y):"Tracks the target";
            sizingNote.text=id==Region.Targets?(draft.Targets==TargetPlacement.Follow?
                "Moves below chat and kills.\nChange this in Readouts.":draft.Targets==TargetPlacement.Hidden?
                    "Hidden in all views.\nShow it in Readouts.":"Stays where you place it."):
                id==Region.TracerCam?"Camera frame   "+Number(box.width)+" x "+Number(box.height)+
                    (draft.TraceEnabled?"\nDrag to move the window.":"\nUse Readouts to place it."):
                "Applies to all aircraft.\nUndo reverses one edit.";
            RefreshHeight();
            foreach(var b in nudges)b.interactable=canMove;
            for(int i=0;i<3;i++){
                bool enabled=i==0?HudLayout.Resizable(id):i!=1||HudLayout.Info(id).HasType;
                sliders[i].interactable=enabled;
                sliders[i].SetValueWithoutNotify(i==0?pose.Size:i==1?pose.Type:draft.Font);
                readings[i].text=enabled?Mathf.RoundToInt(sliders[i].value*100)+"%":"--";
            }
            undo.interactable=Session.CanUndo;
            if(revision!=draft.Revision){revision=draft.Revision;hud.Changed();}
        }
        private Rect ScreenRect(RectTransform rt)
        {
            var cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            rt.GetWorldCorners(corners);
            var tl=RectTransformUtility.WorldToScreenPoint(cam,corners[1]);
            var br=RectTransformUtility.WorldToScreenPoint(cam,corners[3]);
            return new Rect(tl.x,Screen.height-tl.y,br.x-tl.x,tl.y-br.y);
        }
        private void OnGUI()
        {
            if(!preview || !canvas || !canvas.isActiveAndEnabled || Event.current.type!=EventType.Repaint ||
                !FlightviewPlugin.Instance || !hub || !hub.PreviewVisible)return;
            if(hub.ActiveTab=="Radar"){PaintScopePreview();return;}
            if(hub.ActiveTab=="Targeting"){PaintLockPreview();return;}
            if(hub.ActiveTab!="HUD")return;
            if(lastWidth!=Screen.width||lastHeight!=Screen.height)RefreshHeight();
            example.DrawEditor(ScreenRect(preview),attitude,Session,Session.ShowAlerts);
            if(Session.Run.Points>0 && Mathf.Abs(lastFit-example.ExampleFit)>.001f){
                RefreshHeight();
                lastFit=example.ExampleFit;
                float heightPx=Session.Draft.Height(Session.Selected,Session.Run.Points)*HudLayout.OutputScale;
                if(lastFit<.999f)heightInfo.text=Number(heightPx)+" screen px.\nFits to "+Number(heightPx*lastFit)+" px.";
            }
        }
    }
}
