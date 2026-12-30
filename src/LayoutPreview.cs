using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private readonly List<CockpitAlerts.Notice> examples=new List<CockpitAlerts.Notice>();
        private NativeStoreDisplay examplePanel;
        private UnityEngine.Sprite[] exampleSymbols;
        private Region sampleGroup;
        private int samplePoints;
        internal float ExampleFit {get; private set;}
        private void TraceExample()
        {
            if(!Layout.Available(Region.TracerCam))return;
            Group(Region.TracerCam);
            Rect frame=Layout.DefaultBox(Region.TracerCam);
            Sprite("solid",frame,new Color(.035f,.10f,.13f,1f));
            Color edge=Tint(Green,.76f);
            StrokeRect(frame,1.5f,edge);
            Vector2 c=frame.center;
            const string title="TRACERCAM";
            Text(c.x-Measure(title,21)*.5f,c.y-10,title,21,Green);
        }

        // Only borrow sprites for the four fictional sample positions. No live
        // position, target state or reference to an aircraft enters the preview.
        private void SampleIcons(FlightHudOverlay live)
        {
            exampleSymbols=new UnityEngine.Sprite[4];
            if(live!=null)foreach(var c in live.contacts)
            {
                if(!c.Unit || !c.MapIcon)continue;
                int kind=c.Unit is Aircraft ? 0 : c.Unit is Ship ? 3 : c.MissileSymbol ? 2 : 1;
                if(exampleSymbols[kind])continue;
                bool orient;
                exampleSymbols[kind]=ContactSprite(c,true,out orient);
            }
            // Options can be opened at the main menu with no active contact
            // list. Sample already loaded native definitions once per editor.
            // Never load a prefab or instantiate a unit just to get an icon.
            if(exampleSymbols[0] && exampleSymbols[1] && exampleSymbols[2] && exampleSymbols[3])return;
            foreach(var def in Resources.FindObjectsOfTypeAll<UnitDefinition>()){
                if(!def || !def.mapIcon)continue;
                int slot;
                switch(def.jsonKey){
                    case "Multirole1":slot=0;break;
                    case "AFV8_APC":slot=1;break;
                    case "AAM1":slot=2;break;
                    case "Frigate1":slot=3;break;
                    default:continue;
                }
                if(!exampleSymbols[slot] && NativeInk.CanShow(def.mapIcon))exampleSymbols[slot]=def.mapIcon;
            }
        }
        internal ScopePlan PreviewPlan;
        internal bool HasSampleSymbols
        {
            get{return exampleSymbols!=null && exampleSymbols[0] && exampleSymbols[1];}
        }
        internal void DrawRange(Rect screen,bool regional,float extent,float distance,float clock)
        {
            if(screen.width<=0 || screen.height<=0 || extent<=0)return;
            var matrix=GUI.matrix;var tint=GUI.color;int depth=GUI.depth;
            var box=data.Widgets["scope"].Rect;
            var own=regional?box.center:data.Widgets["rangeRingLarge"].Rect.center;
            float scale=screen.width/box.width;
            try{
                GUI.depth=-55;
                GUI.matrix=Matrix4x4.TRS(screen.position,Quaternion.identity,new Vector3(scale,scale,1))*
                    Matrix4x4.Translate(new Vector3(-box.x,-box.y,0));
                Sprite("solid",box,HudTheme.MapBacking);
                if(regional)Sprite("gridLines",box,Tint(Green,.5f));
                else{
                    GUI.BeginGroup(box);
                    try{
                        foreach(var key in RadarLayers){
                            var w=data.Widgets[key];var local=w.Rect;local.position-=box.position;
                            Sprite(w.Sprite,local,Tint(Green,w.Alpha));
                        }
                    }finally{GUI.EndGroup();}
                    DrawRadarSweep(own,box,32*Mathf.Sin(clock*1.7f));
                }
                // Keep all sample markers inside the same display, including
                // the first frames after a jump from near to far.
                var center=box.width*.5f;
                float x=Mathf.Min(center-17,center*distance/extent);
                var selected=own+new Vector2(x,-x*.38f);
                if(regional)selected=own+new Vector2(x,0);
                ExampleIcon(0,"mapAir",selected,20,38,MapColor(false,true,false,PreviewPlan.AlternateEnemyColors));
                StrokeRect(new Rect(selected.x-14,selected.y-14,28,28),1.5f,new Color(.5f,.91f,1f,1));
                float near=(regional?PreviewPlan.Region.Near:PreviewPlan.Radar.Near)/extent;
                float d=Mathf.Clamp(near*center,49,center-15);
                ExampleIcon(1,"mapSurface",own+new Vector2(-d*.63f,-d*.68f),16,0,MapColor(false,true,false,PreviewPlan.AlternateEnemyColors,true));
                ExampleIcon(0,"mapAir",own+new Vector2(-d*.8f,d*.47f),18,-42,MapColor(true,false));
                DrawMapGlyph("mapOwnship",own,21,regional?28:0,Green);
                DrawScopeFrame(box);
            }finally{GUI.color=tint;GUI.matrix=matrix;GUI.depth=depth;}
        }
        private void ExampleIcon(int index,string shape,Vector2 point,float size,float angle,Color ink)
        {
            if((PreviewPlan??DisplayPlan).NativeIcons && exampleSymbols!=null &&
                DrawNativeSymbol(exampleSymbols[index],point,size,angle,ink))return;
            DrawMapGlyph(shape,point,size,angle,ink);
        }

        // A separate presenter for Options. No live plotting, event subscriptions, player inputs,
        // camera changes, or calls to the aircraft's selection and firing routines.
        internal FlightHudOverlay(FlightData source,HudLayout draft,FlightHudOverlay live)
        {
            data=source;custom=draft;
            targetLines.Add(new TargetLine("FS-12 Revoker",true));
            targetLines.Add(new TargetLine("TA-30 Compass",false));
            UpdateAirData("2.7°",Green,"0.72",Green);
            speed="470";altitude="1886";tapeSpeed=470;tapeAltitude=1886;
            clock="01:23:40";score="001250";
            chaseFuel="FUEL 72%";fuelFraction=.72f;
            gSample=new GSample(1f,5.9f);terrainReading="AGL 1422ft";verticalSpeedReading="V/S -3740fpm";
            if(live!=null)examplePanel=live.StoreDisplay;
            SampleIcons(live);
            if(live!=null && live.rows.Count>0 && live.rows.Count==live.counts.Count){
                rows.AddRange(live.rows);counts.AddRange(live.counts);
                selectedRow=live.selectedRow;countermeasureRow=live.countermeasureRow;
            }else{
                rows.AddRange(new[]{"GUN 25MM ROT","AGM-48","AGR-18","PAB-250","FLR"});
                counts.AddRange(new[]{"960","6","14","2","64"});
                selectedRow=1;countermeasureRow=4;
            }
        }

        private void ExampleNotice(CockpitAlerts.Position at,string text,Color ink)
        {
            examples.Add(new CockpitAlerts.Notice{Location=at,Text=text,Color=ink});
        }
        private void ExampleRadar()
        {
            var rect=data.Widgets[Layout.Wide?"wideMap":"scope"].Rect;
            Group(Layout.Wide?Region.Map:Region.Radar);
            ScopeHeader(rect,true,true,rect.width*.5f/(Layout.Wide?(PreviewPlan??DisplayPlan).Region.Middle:(PreviewPlan??DisplayPlan).Radar.Middle));
            Sprite("solid",rect,HudTheme.MapBacking);
            var own=Layout.Wide?rect.center:data.Widgets["rangeRingLarge"].Rect.center;
            if(Layout.Wide)Sprite("gridLines",rect,Tint(Green,.56f));
            else
            {
                GUI.BeginGroup(rect);
                try {
                    foreach(var key in RadarLayers){
                        var w=data.Widgets[key];var r=w.Rect;r.position-=rect.position;
                        Sprite(w.Sprite,r,Tint(Green,w.Alpha));
                    }
                }finally{GUI.EndGroup();}
                DrawRadarSweep(own,rect,21);
            }
            float size=MapSymbolScale(false);
            ExampleIcon(0,"mapAir",own+new Vector2(46,-126),16*size,40,MapColor(true,false));
            ExampleIcon(1,"mapSurface",own+new Vector2(-46,-98),13*size,0,MapColor(false,true,false,(PreviewPlan??DisplayPlan).AlternateEnemyColors));
            ExampleIcon(2,"mapMissile",own+new Vector2(-61,-50),13*size,125,MapColor(false,true,false,(PreviewPlan??DisplayPlan).AlternateEnemyColors));
            ExampleIcon(3,"mapShip",own+new Vector2(82,25),17*size,27,MapColor(true,false));
            DrawMapGlyph("mapOwnship",own,20*size,0,Green);
            DrawScopeFrame(rect);
        }
        private void ExampleAircraft()
        {
            Group(Region.Aircraft);
            var center=data.Widgets["airframe"].Rect.center;
            if(examplePanel==null || !DrawNativeSymbol(examplePanel.AircraftSymbol,center,123,0,Green))
                Center("mapOwnship",center,100,112,Green);
            foreach(int sign in new[]{-1,1}){
                Vector2 at=center+new Vector2(sign*99,11);
                Sprite store=examplePanel!=null?examplePanel.LeftSymbol:null;
                bool rotate=store && store.rect.width>store.rect.height;
                if(!DrawNativeSymbol(store,at,72,rotate?-90:0,Green))Center("mapMissile",at,33,43,Green);
            }
            Vector2 cm=data.Widgets["countermeasure"].Rect.center;
            if(examplePanel==null || !DrawNativeSymbol(examplePanel.ActiveDefense,cm,23,0,Green))
                for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)StrokeRect(new Rect(cm.x+7*i-2.5f,cm.y+7*j-2.5f,5,5),1,Green);
        }
        private void GridPreview(LayoutSession session)
        {
            if(Layout.Grid==0)return;
            // The editor is a miniature of the full HUD. Keep subdivisions sparse
            // on handhelds. The two tracking guides always mark the exact snap.
            float line=1f/canvasScale;
            int step=Layout.Grid;
            while(step*canvasScale<6f)step*=2;
            if(!session.Adjusting)step=60;
            var light=new Color(.48f,.75f,.86f,.065f);
            var major=new Color(.48f,.75f,.86f,.125f);
            var axis=new Color(.48f,.82f,.93f,.25f);
            for(int x=960%step==0?step:960%step;x<1920;x+=step)
                Sprite("solid",new Rect(x-line*.5f,0,line,1080),x==960?axis:x%60==0?major:light);
            for(int y=540%step==0?step:540%step;y<1080;y+=step)
                Sprite("solid",new Rect(0,y-line*.5f,1920,line),y==540?axis:y%60==0?major:light);
        }
        internal void DrawEditor(Rect screen,Transform attitude,LayoutSession session,bool alerts)
        {
            var matrix=GUI.matrix;
            var tint=GUI.color;
            int depth=GUI.depth;
            try
            {
                GUI.depth=-55;
                canvasScale=Mathf.Min(screen.width/1920,screen.height/1080);
                if(canvasScale<=0)return;
                instrumentMatrix=Matrix4x4.TRS(screen.position,Quaternion.identity,new Vector3(canvasScale,canvasScale,1));
                GUI.matrix=instrumentMatrix;
                sampleGroup=session.Selected;
                samplePoints=session.Run.Points;
                ExampleFit=1f;
                SetLayoutMode();
                Cockpit=!Layout.Chase;
                GridPreview(session);
                examples.Clear();
                fuelColor=Green;
                bool approach=alerts || session.Selected==Region.Approach;
                bool braking=alerts || session.Selected==Region.Throttle;
                ExampleNotice(CockpitAlerts.Position.Gear,approach?"GEAR EXTENDING":"GEAR DOWN",Green);
                ExampleNotice(CockpitAlerts.Position.FlightMode,"FLIGHT ASSIST OFF",Green);
                warning=alerts || session.Selected==Region.Urgent;
                showWarning=true;
                warningTypeLine=warning ? "IR" : null;
                ExampleNotice(CockpitAlerts.Position.Incoming,"IR   1.2 nm",Alert);
                if(alerts || session.Selected==Region.Speed)ExampleNotice(CockpitAlerts.Position.Speed,"OVERSPEED",Alert);
                if(braking)ExampleNotice(CockpitAlerts.Position.Power,"AIRBRAKE",Green);
                if(alerts || session.Selected==Region.Rotor)ExampleNotice(CockpitAlerts.Position.Rotor,"LOW RPM",Alert);
                if(alerts || session.Selected==Region.Stall)ExampleNotice(CockpitAlerts.Position.Stall,"STALL",Alert);
                if(approach)ExampleNotice(CockpitAlerts.Position.Approach,"LOWER GEAR",Alert);
                if(alerts || session.Selected==Region.Terrain)ExampleNotice(CockpitAlerts.Position.Terrain,"PULL UP",Alert);
                if(alerts || session.Selected==Region.Damage)ExampleNotice(CockpitAlerts.Position.Damage,"LEFT WING DAMAGED",Alert);
                if(alerts || session.Selected==Region.Systems)ExampleNotice(CockpitAlerts.Position.General,"NAV LIGHTS ON",Green);
                TraceExample();
                ExampleRadar();
                ExampleAircraft();
                DisplayFixed(null,attitude,72,braking?0f:1f,session.PreviewClock,examples);
                Group(Region.Free);
                Rect r=Layout.Box(session.Selected);
                Color focus=new Color(.45f,.87f,1f,1);
                if(session.Adjusting){
                    var guide=Tint(focus,.66f);
                    float hair=1f/canvasScale;
                    Sprite("solid",new Rect(r.center.x-hair*.5f,0,hair,1080),guide);
                    Sprite("solid",new Rect(0,r.center.y-hair*.5f,1920,hair),guide);
                }
                StrokeRect(r,1.5f/canvasScale,focus);
                if(HudLayout.Resizable(session.Selected)){
                    var handle=LayoutSession.Handle(r);
                    Sprite("solid",handle,focus);
                    Sprite("solid",new Rect(handle.x+5,handle.y+5,16,16),Color.black);
                }
            }
            finally{GUI.matrix=matrix;GUI.color=tint;GUI.depth=depth;}
        }
    }
}
