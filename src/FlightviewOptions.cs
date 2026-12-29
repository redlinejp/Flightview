using System;
using System.Globalization;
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
        internal FlightviewPage Page;
        internal bool Tracking;
        public void OnPointerDown(PointerEventData data){Page.Session.Snapshot();Tracking=true;}
        public void OnPointerUp(PointerEventData data){Tracking=false;}
        public void OnEndDrag(PointerEventData data){Tracking=false;}
    }

    internal sealed partial class FlightviewPage:MonoBehaviour
    {
        [SerializeField] internal TMP_FontAsset Face;
        internal LayoutSession Session;
        private readonly Vector3[] corners=new Vector3[4];
        private RectTransform surface,sheet,preview;
        private FlightHudOverlay example;
        private Transform attitude;
        private TMP_Text selected,position,state,viewName,mapName,alertName;
        private TMP_Text[] readings=new TMP_Text[3];
        private Slider[] sliders=new Slider[3];
        private Button[] nudges=new Button[4];
        private Button undo,save,revert,prevText,nextText,smaller,larger,automatic;
        private TMP_Text video,snap,targetMode,runName,height,heightInfo;
        private static readonly Reading[] readingsToShow={Reading.Angle,Reading.Mach,Reading.G,Reading.Peak,Reading.AGL,Reading.Vertical,Reading.All};
        private static readonly string[] visibilityNames={"AOA","Mach","G","Peak G","AGL","V/S","All six"};
        private readonly TMP_Text[] visibility=new TMP_Text[readingsToShow.Length];
        private const float PageHeight=974;
        private int lastWidth,lastHeight;
        private float lastFit;
        private Canvas canvas;
        private bool syncing;
        private int revision=-1;
        private static readonly Color Field=new Color(.055f,.093f,.126f,1);
        private static readonly Color Bar=new Color(.127f,.197f,.254f,1);
        private static readonly Color Cloth=new Color(.09f,.141f,.18f,1);
        private static readonly Color Accent=new Color(.52f,.88f,1,1);
        private static readonly Color Subtle=new Color(.72f,.82f,.89f,1);

        private RectTransform RectNode(Transform parent,string objectName,float x,float y,float w,float h)
        {
            var r=(RectTransform)new GameObject(objectName,typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=r.pivot=Vector2.up;
            r.anchoredPosition=new Vector2(x,-y);
            r.sizeDelta=new Vector2(w,h);return r;
        }
        private Image Paint(RectTransform node,Color shade,bool input=false)
        {
            var image=node.gameObject.AddComponent<Image>();image.color=shade;image.raycastTarget=input;
            return image;
        }
        private TMP_Text Label(Transform parent,string caption,float x,float y,float w,float h,float size,
            TextAlignmentOptions align=TextAlignmentOptions.Left)
        {
            var label=RectNode(parent,"Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            if(Face)label.font=Face;
            label.fontSize=size;label.enableAutoSizing=true;label.fontSizeMin=Mathf.Min(15,size);label.fontSizeMax=size;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.alignment=align;label.color=Color.white;label.raycastTarget=false;
            label.text=caption;return label;
        }
        private Button Action(string name,float x,float y,float w,float h,Action click,bool active=false)
        {
            var r=RectNode(sheet,name,x,y,w,h);
            var face=Paint(r,Color.white,true);
            var b=r.gameObject.AddComponent<Button>();
            b.targetGraphic=face;
            var palette=b.colors;
            palette.normalColor=active?new Color(.055f,.40f,.57f,1):Bar;
            palette.selectedColor=palette.highlightedColor=new Color(.17f,.46f,.62f,1);
            palette.pressedColor=new Color(.055f,.30f,.41f,1);
            palette.disabledColor=Cloth;palette.fadeDuration=.07f;b.colors=palette;
            b.onClick.AddListener(()=>click());
            Label(r,name,5,1,w-10,h-2,24,TextAlignmentOptions.Center);
            return b;
        }
        private Slider TrackSlider(string name,float x,float y,float width)
        {
            var r=RectNode(sheet,name,x,y,width,43);
            Paint(r,Color.clear,true);
            var track=RectNode(r,"Track",10,17,width-20,9);Paint(track,Bar);
            var fill=RectNode(track,"Level",0,0,width-20,9);
            fill.anchorMin=Vector2.zero;fill.anchorMax=Vector2.one;fill.offsetMin=fill.offsetMax=Vector2.zero;
            Paint(fill,Accent);
            var thumb=RectNode(track,"Adjust",0,0,20,34);thumb.pivot=new Vector2(.5f,.5f);
            thumb.anchoredPosition=Vector2.zero;thumb.sizeDelta=new Vector2(20,25);
            var handle=Paint(thumb,Color.white,true);
            var s=r.gameObject.AddComponent<Slider>();
            s.targetGraphic=handle;s.fillRect=fill;s.handleRect=thumb;
            return s;
        }
        private void ScaleRow(int index,float y,string name,float min,float max)
        {
            Label(sheet,name,1256,y,199,37,22).color=Subtle;
            readings[index]=Label(sheet,"100%",1455,y,104,37,23,TextAlignmentOptions.Right);
            var s=TrackSlider(name,1257,y+37,300);
            var gesture=s.transform.gameObject.AddComponent<SliderGesture>();gesture.Page=this;
            s.minValue=min;s.maxValue=max;s.value=1;
            s.onValueChanged.AddListener(v=>{
                if(syncing)return;
                if(!gesture.Tracking)Session.Snapshot();
                Session.Change(index,Mathf.Round(v*100)/100f);Refresh();
            });
            sliders[index]=s;
        }
        internal void Step(int index,float increment){
            Session.Snapshot();Session.Change(index,sliders[index].value+increment);Refresh();
        }
        private Button SmallButton(string id,string caption,float x,float width,Action click){
            var button=Action(id,x,781,width,50,click);
            button.GetComponentInChildren<TMP_Text>().text=caption;
            return button;
        }
        private void ReadoutButtons()
        {
            Label(sheet,"Readouts",28,846,130,50,24).color=Subtle;
            Label(sheet,"Pilot only",500,846,130,50,23,TextAlignmentOptions.Center).color=Subtle;
            float[] x={164,326,636,785,977,1129,1290};
            float[] width={154,158,141,184,144,145,282};
            for(int i=0;i<readingsToShow.Length;i++){
                var item=readingsToShow[i];
                visibility[i]=Action(visibilityNames[i],x[i],846,width[i],50,()=>{
                    Session.ToggleReading(item);Refresh();
                }).GetComponentInChildren<TMP_Text>();
            }
        }
        private void Build()
        {
            var mod=FlightviewPlugin.Instance;
            Session=new LayoutSession(mod.Data.Layout,mod.PreviewClock);
            example=new FlightHudOverlay(mod.Data,Session.Draft,mod.Instruments);
            surface=(RectTransform)transform;
            canvas=GetComponentInParent<Canvas>();
            sheet=RectNode(surface,"Layout editor",0,0,1600,PageHeight);
            sheet.pivot=sheet.anchorMin=sheet.anchorMax=new Vector2(.5f,.5f);
            sheet.anchoredPosition=Vector2.zero;
            Paint(sheet,Field,true);
            attitude=new GameObject("Instrument sample attitude").transform;
            attitude.SetParent(transform,false);attitude.rotation=Quaternion.Euler(3f,0,3);
            Label(sheet,"Flightview",28,15,161,58,32);
            viewName=Action("Cockpit",195,20,144,50,()=>{Session.View(!Session.Draft.Chase,Session.Draft.Wide);Refresh();}).GetComponentInChildren<TMP_Text>();
            mapName=Action("Radar",346,20,105,50,()=>{Session.View(Session.Draft.Chase,!Session.Draft.Wide);Refresh();}).GetComponentInChildren<TMP_Text>();
            alertName=Action("Show alerts",458,20,151,50,()=>{Session.ShowAlerts=!Session.ShowAlerts;Refresh();}).GetComponentInChildren<TMP_Text>();
            snap=Action("Snap",616,20,112,50,()=>{Session.CycleGrid();Refresh();}).GetComponentInChildren<TMP_Text>();
            video=Action("TracerCam",735,20,187,50,()=>{Session.ToggleTrace();Refresh();}).GetComponentInChildren<TMP_Text>();
            targetMode=Action("Targets",929,20,197,50,()=>{Session.CycleTargets();Refresh();}).GetComponentInChildren<TMP_Text>();
            undo=Action("Undo",1133,20,111,50,()=>{Session.Undo();Refresh();});
            revert=Action("Revert",1251,20,113,50,()=>{Session.Revert();Refresh();});
            save=Action("Save layout",1371,20,201,50,Save,true);

            preview=RectNode(sheet,"Move instruments",28,94,1184,666);
            Paint(preview,new Color(.08f,.147f,.207f,1),true);
            preview.gameObject.AddComponent<PreviewPointer>().Page=this;
            Paint(RectNode(sheet,"Instrument inspector",1230,94,342,666),Cloth);
            Label(sheet,"INSTRUMENT",1256,114,282,31,20).color=Accent;
            Action("<",1256,155,46,50,()=>{Session.Browse(-1);Refresh();});
            selected=Label(sheet,"",1304,150,197,60,25,TextAlignmentOptions.Center);
            Action(">",1503,155,46,50,()=>{Session.Browse(1);Refresh();});
            position=Label(sheet,"",1255,224,300,33,20,TextAlignmentOptions.Center);
            ScaleRow(0,271,"Size",.55f,1.9f);
            ScaleRow(1,366,"Group text",.7f,1.6f);
            ScaleRow(2,461,"All text",.72f,1.55f);
            string[] signs={"Left","Up","Down","Right"};
            for(int i=0;i<4;i++){
                int dx=i==0?-1:i==3?1:0,dy=i==1?-1:i==2?1:0;
                nudges[i]=Action(signs[i],1256+i*76,570,70,46,()=>{Session.Nudge(dx,dy);Refresh();});
            }
            Action("Reset instrument",1256,634,298,46,()=>{Session.Restore(false);Refresh();});
            Action("Reset all",1256,691,298,46,()=>{Session.Restore(true);Refresh();});
            Label(sheet,"Text",28,781,62,50,24).color=Subtle;
            prevText=SmallButton("Previous text","<",96,52,()=>{Session.BrowseText(-1);Refresh();});
            runName=Label(sheet,"",154,781,233,50,24,TextAlignmentOptions.Center);
            nextText=SmallButton("Next text",">",393,52,()=>{Session.BrowseText(1);Refresh();});
            smaller=SmallButton("Smaller","-",469,52,()=>{Session.AdjustHeight(-1);Refresh();});
            height=Label(sheet,"",526,781,169,50,25,TextAlignmentOptions.Center);height.color=Accent;
            larger=SmallButton("Larger","+",700,52,()=>{Session.AdjustHeight(1);Refresh();});
            automatic=SmallButton("Automatic height","Auto",762,100,()=>{Session.AdjustHeight(0);Refresh();});
            heightInfo=Label(sheet,"",884,781,686,50,23);heightInfo.color=Subtle;
            ReadoutButtons();
            state=Label(sheet,"",28,906,675,50,22);state.color=Accent;
            if(mod.TargetOptions!=null)
            {
                Label(sheet,"Drag or scroll",704,906,204,50,21,TextAlignmentOptions.Right).color=Subtle;
                Action("Targeting",920,906,200,50,ShowTargeting,true).GetComponentInChildren<TMP_Text>().text="AceTargeting";
            }
            else Label(sheet,"Drag to move. Scroll to resize.",710,906,410,50,22,TextAlignmentOptions.Right).color=Subtle;
            Action("Radar and maps",1133,906,225,50,ShowRadar,true);
            controlsButton=Action("Controls",1371,906,201,50,ShowControls,true);
            Refresh();Fit();
        }
        private void Save()
        {
            try{Session.Commit(FlightviewPlugin.LayoutPath);revision=-1;Refresh();state.text="Layout saved. The changes apply to all aircraft.";}
            catch(Exception e) {state.text="Could not save. Your edits are still here.";FlightviewPlugin.Instance.Notice(e.Message);}
        }
        private void Start(){Build();}
        private void Fit(){
            if(!sheet||!surface)return;
            float s=Mathf.Min(surface.rect.width/1600,surface.rect.height/PageHeight);
            if(s>0){sheet.localScale=new Vector3(s,s,1);if(radarSheet)radarSheet.localScale=sheet.localScale;if(targetSheet)targetSheet.localScale=sheet.localScale;}
        }
        private void OnRectTransformDimensionsChange(){Fit();}
        private static string Number(float v){return v.ToString("0.##",CultureInfo.InvariantCulture);}
        private void RefreshHeight()
        {
            var id=Session.Selected;
            var draft=Session.Draft;
            var run=Session.Run;
            bool hasType=run.Points>0;
            float h=hasType?draft.Height(id,run.Points):0f;
            runName.text=hasType?run.Name:"No text";
            prevText.interactable=nextText.interactable=Session.Runs.Length>1;
            smaller.interactable=hasType && h>6.001f;
            larger.interactable=hasType && h<47.999f;
            automatic.interactable=hasType && draft.HasHeight(id,run.Points);
            height.text=hasType?Number(h)+" HUD px":"--";
            lastFit=1f;
            heightInfo.text=hasType?Number(h*HudLayout.OutputScale)+" screen px before fitting. Match HUD px across items.":"This instrument has no adjustable text.";
            if(id==Region.Targets)
                heightInfo.text=Number(h*HudLayout.OutputScale)+" screen px   /   "+
                    (draft.Targets==TargetPlacement.Follow?"Follows chat and kill feed.":"Fixed at the saved position.");
            if(id==Region.TracerCam){
                Rect rect=draft.VideoFrame(new Rect(0,0,Screen.width,Screen.height));
                heightInfo.text=Number(rect.width)+" x "+Number(rect.height)+" px   /   Single-player pod and shot view";
            }
            lastWidth=Screen.width;lastHeight=Screen.height;
        }
        internal void Refresh()
        {
            var id=Session.Selected;
            var draft=Session.Draft;
            var pose=draft.Get(id);
            var box=draft.Box(id);bool canMove=HudLayout.Movable(id);
            viewName.text=draft.Chase?"Chase view":"Pilot view";
            mapName.text=draft.Wide?"Large map":"Radar";
            targetMode.text=draft.Targets==TargetPlacement.Follow?"Targets auto":
                draft.Targets==TargetPlacement.Fixed?"Targets fixed":"Targets off";
            for(int i=0;i<readingsToShow.Length;i++){
                var item=readingsToShow[i];
                bool on=draft.Shows(item);
                visibility[i].text=item==Reading.All?(on?"Hide all six":"Show all six"):visibilityNames[i]+(on?" on":" off");
                visibility[i].color=item==Reading.All?Color.white:(on?Accent:Subtle);
            }
            video.text=draft.TraceEnabled?"TracerCam on":"TracerCam off";
            alertName.text=Session.ShowAlerts?"Hide alerts":"Show alerts";
            selected.text=HudLayout.Info(id).Label;
            position.text=canMove ? "X  "+Number(box.center.x)+"     Y  "+Number(box.center.y):"Tracks the target";
            snap.text=draft.Grid==0 ? "Snap off" : "Snap "+draft.Grid;
            RefreshHeight();
            foreach(var b in nudges)b.interactable=canMove;
            syncing=true;
            for(int i=0;i<3;i++){
                bool enabled=i==0?HudLayout.Resizable(id):i!=1||HudLayout.Info(id).HasType;
                var s=sliders[i];s.interactable=enabled;
                s.value=i==0?pose.Size:i==1?pose.Type:draft.Font;
                readings[i].text=enabled?Mathf.RoundToInt(s.value*100)+"%":"--";
            }
            syncing=false;
            undo.interactable=Session.CanUndo;
            if(revision!=draft.Revision){
                revision=draft.Revision;
                save.interactable=revert.interactable=Session.Dirty;
                state.text=save.interactable?"Unsaved changes. Save before leaving this page.":"Sample instruments. Saved changes apply to all aircraft.";
            }
        }
        private void OnGUI()
        {
            if(onControls || onRadar || onTargeting || !preview || !canvas || !canvas.isActiveAndEnabled || Event.current.type!=EventType.Repaint || !FlightviewPlugin.Instance)return;
            if(lastWidth!=Screen.width||lastHeight!=Screen.height)RefreshHeight();
            var cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            preview.GetWorldCorners(corners);
            var tl=RectTransformUtility.WorldToScreenPoint(cam,corners[1]);
            var br=RectTransformUtility.WorldToScreenPoint(cam,corners[3]);
            example.DrawEditor(new Rect(tl.x,Screen.height-tl.y,br.x-tl.x,tl.y-br.y),attitude,Session,Session.ShowAlerts);
            if(Session.Run.Points>0 && Mathf.Abs(lastFit-example.ExampleFit)>.001f){
                RefreshHeight();
                lastFit=example.ExampleFit;
                float heightPx=Session.Draft.Height(Session.Selected,Session.Run.Points)*HudLayout.OutputScale;
                if(lastFit<.999f)heightInfo.text=Number(heightPx)+" screen px. Narrowest sample fits to "+Number(heightPx*lastFit)+" px.";
            }
        }
    }
}
