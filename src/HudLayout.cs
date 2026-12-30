using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Flightview
{
    [Flags]
    internal enum Reading
    {
        None=0, Angle=1, Mach=2, G=4, Peak=8, AGL=16, Vertical=32,
        All=Angle|Mach|G|Peak|AGL|Vertical
    }
    internal enum TargetPlacement { Follow, Fixed, Hidden }
    internal enum Region
    {
        Free,Compass,Speed,Altitude,Fuel,Throttle,Pitch,Motion,Height,Power,Weapons,Aircraft,
        Radar,Map,Threats,Gear,Approach,FlightModes,Stall,Terrain,Rotor,Systems,Clock,TracerCam,Damage,Urgent,Targets,Count
    }

    // Normalized presentation only. No projection used by aiming, picking, or guidance
    // ever passes through these transforms. Identity is the authored Flightview layout.
    internal sealed partial class HudLayout
    {
        internal struct Pose
        {
            internal float X,Y,Size,Type;
            internal static Pose Standard { get {return new Pose{Size=1,Type=1};} }
        }
        internal struct Definition
        {
            internal string Label;
            internal Rect Box,Chase;
            internal bool HasType;
            internal Region Parent;
        }
        private readonly Pose[] values=new Pose[(int)Region.Count];
        private static readonly Definition[] groups=Define();
        internal float Font=1;
        internal Reading Hidden {get;private set;}
        internal bool Shows(Reading reading){return (Hidden&reading)!=reading;}
        internal void HideReadings(Reading hidden){
            if((hidden&~Reading.All)!=0 || hidden==Hidden)return;
            Hidden=hidden;
            Revision++;
        }
        internal TargetPlacement Targets {get;private set;}
        internal void SetTargets(TargetPlacement mode){
            if(mode!=Targets){Targets=mode;Revision++;}
        }
        internal bool TraceEnabled {get;private set;}
        // A temporary editor capability. Keep the saved frame if TracerCam is removed.
        internal bool CameraAvailable=true;
        internal void EnableTrace(bool enabled){
            if(TraceEnabled!=enabled){TraceEnabled=enabled;Revision++;}
        }
        internal int Grid {get;private set;}
        internal void SetGrid(int value){
            if(value!=0 && value!=5 && value!=10 && value!=20)return;
            if(Grid!=value){Grid=value;Revision++;}
        }
        internal bool Chase;
        internal bool Wide;
        // These two measurements are runtime bounds, never player settings.
        internal bool ShowClock;
        internal int WeaponLines;
        internal float WeaponSpacing=28f;
        internal int Revision {get; private set;}
        internal static Definition Info(Region slot){return groups[(int)slot];}

        private static Definition[] Define()
        {
            var g=new Definition[(int)Region.Count];
            Action<Region,string,float,float,float,float> add=(id,name,x,y,w,h)=>{
                var box=new Rect(x,y,w,h);
                g[(int)id]=new Definition{Label=name,Box=box,Chase=box,HasType=true};
            };
            add(Region.Free,"Default",0,0,1920,1080);
            add(Region.Compass,"Compass",802,300,316,48);
            // Mirrored group pivots on the design grid, including warning room.
            add(Region.Speed,"Airspeed",542,453,176,174);
            add(Region.Altitude,"Altitude",1202,453,176,174);
            add(Region.Fuel,"Fuel",656,340,142,435);
            add(Region.Throttle,"Throttle",1100,340,192,458);
            g[(int)Region.Fuel].Chase=new Rect(542,601,160,34);
            g[(int)Region.Throttle].Chase=new Rect(1215,601,164,58);
            add(Region.Pitch,"Pitch ladder",742,340,436,400);
            add(Region.Motion,"G load",527,623,176,44);
            add(Region.Height,"AGL and climb",1215,601,204,68);
            add(Region.Power,"Fan or nozzle",1347,372,122,138);
            add(Region.Weapons,"Weapons",1500,536,329,316);
            add(Region.Aircraft,"Aircraft status",1536,870,324,180);
            g[(int)Region.Aircraft].HasType=false;
            add(Region.Radar,"Radar",100,690,300,335);
            add(Region.Map,"Expanded map",100,520,470,505);
            add(Region.Threats,"Threat reports",100,575,300,114);
            // Gear and threat notices inherit the neighbouring instrument transform.
            add(Region.Gear,"Gear status",1217,564,186,34);
            add(Region.Approach,"Gear warnings",1215,450,162,36);
            add(Region.FlightModes,"Flight modes",784,222,352,66);
            add(Region.Stall,"Stall warning",900,568,120,42);
            // Fixed to the viewport, equal distances above and below the sight.
            add(Region.Urgent,"Central warning",823,427,274,42);
            add(Region.Terrain,"Terrain warning",867,611,186,42);
            add(Region.Rotor,"RPM and VRS",1308,295,200,73);
            add(Region.Systems,"System notices",741,19,438,201);
            add(Region.Clock,"Time and score",100,53,278,71);
            add(Region.Targets,"Target list",100,53,320,174);
            add(Region.TracerCam,"TracerCam",1350,55,480,270);
            g[(int)Region.TracerCam].HasType=false;
            add(Region.Damage,"Damage alerts",1536,837,324,32);
            g[(int)Region.Damage].Parent=Region.Aircraft;
            // Keep associated indications attached until the user supplies an offset.
            g[(int)Region.Approach].Parent=Region.Altitude;
            g[(int)Region.Rotor].Parent=Region.Power;
            g[(int)Region.Gear].Parent=Region.Altitude;
            return g;
        }
        internal HudLayout(){ResetAll();}
        internal void ResetAll(){
            for(int i=0;i<values.Length;i++)values[i]=Pose.Standard;
            Font=1;Grid=10;Hidden=Reading.None;Targets=TargetPlacement.Follow;TraceEnabled=false;Array.Clear(heights,0,heights.Length);Revision++;
        }
        internal Pose Get(Region slot){return values[(int)slot];}
        internal float TextScale(Region slot){return Font*values[(int)slot].Type;}
        internal static bool Movable(Region slot){return slot>Region.Free && slot<Region.Count;}
        internal static bool Resizable(Region slot){return Movable(slot);}
        internal bool Available(Region slot){
            if(slot==Region.Free || slot==Region.Count)return false;
            if(slot==Region.Motion && !Shows(Reading.G|Reading.Peak))return false;
            if(slot==Region.Height && !Shows(Reading.AGL|Reading.Vertical))return false;
            if(slot==Region.Targets)return Targets!=TargetPlacement.Hidden;
            if(slot==Region.TracerCam)return CameraAvailable && TraceEnabled;
            if(slot==Region.Radar)return !Wide;
            if(slot==Region.Map)return Wide;
            if(slot==Region.Motion || slot==Region.Height || slot==Region.Pitch)return !Chase;
            return true;
        }
        internal Rect DefaultBox(Region slot){
            var d=Info(slot);
            var r=Chase?d.Chase:d.Box;
            if(slot==Region.Targets && ShowClock)r.y+=82;
            if(slot==Region.Threats && Wide){r.y-=170;r.x+=85;}
            if(slot==Region.Weapons && WeaponLines>0){
                float top=Mathf.Min(r.y,Mathf.Max(28f,812-WeaponLines*WeaponSpacing-7));
                r=new Rect(1500,top,329,854-top);
            }
            return r;
        }
        private static float Bound(float value,float min,float max,float fallback) {
            if(float.IsNaN(value)||float.IsInfinity(value))return fallback;
            return Math.Max(min,Math.Min(max,value));
        }
        internal void SetFont(float value){Font=Bound(value,.72f,1.55f,1);Revision++;}
        internal void Set(Region slot,Pose p)
        {
            if(slot<=Region.Free||slot>=Region.Count)return;
            p.Size=Resizable(slot)?Bound(p.Size,.55f,1.9f,1):1;
            p.Type=Info(slot).HasType?Bound(p.Type,.7f,1.6f,1):1;
            p.X=Movable(slot)?Bound(p.X,-1920,1920,0):0;
            p.Y=Movable(slot)?Bound(p.Y,-1080,1080,0):0;
            values[(int)slot]=p;
            Revision++;
        }
        internal struct Mapping {
            internal Vector2 Shift;
            internal float Scale;
            internal Vector2 Point(Vector2 v){return v*Scale+Shift;}
            internal Rect Apply(Rect r){return new Rect(Point(r.position),r.size*Scale);}
            internal Rect Local(Rect r){return new Rect((r.position-Shift)/Scale,r.size/Scale);}
            internal Matrix4x4 Matrix {get{return Matrix4x4.TRS(Shift,Quaternion.identity,new Vector3(Scale,Scale,1));}}
        }
        private Vector2 Anchor(Region slot,Rect box,ref float scale)
        {
            var parent=slot==Region.Threats ? (Wide?Region.Map:Region.Radar) : Info(slot).Parent;
            if(parent==Region.Free)return box.center;
            var mapping=Transform(parent);
            var center=mapping.Point(box.center);
            scale=Bound(scale*mapping.Scale,.55f,1.9f,1);
            // If the player parks the scope against the ceiling, keep its
            // attached threat stack outside the scope, on the lower edge.
            if(slot==Region.Threats && center.y<box.height*scale*.5f){
                var rect=mapping.Apply(DefaultBox(parent));
                float lower=rect.yMax+6+box.height*scale*.5f;
                if(lower+box.height*scale*.5f<=1080)center.y=lower;
                else{
                    center.y=rect.y+box.height*scale*.5f;
                    center.x=rect.center.x<960 ? rect.xMax+box.width*scale*.5f+6 : rect.xMin-box.width*scale*.5f-6;
                }
            }
            return center;
        }
        internal Mapping Transform(Region slot)
        {
            var p=values[(int)slot];var box=DefaultBox(slot);
            float scale=Mathf.Min(p.Size,1080f/box.height);
            var center=Anchor(slot,box,ref scale)+new Vector2(p.X,p.Y);
            var pad=box.size*(scale*.5f);
            center.x=Bound(center.x,pad.x,1920-pad.x,box.center.x);
            center.y=Bound(center.y,pad.y,1080-pad.y,box.center.y);
            return new Mapping{Scale=scale,Shift=center-box.center*scale};
        }
        internal Rect Box(Region slot){return Transform(slot).Apply(DefaultBox(slot));}
        internal Rect VideoFrame(Rect viewport)
        {
            float scale=Mathf.Min(viewport.width/1920f,viewport.height/1080f);
            Rect r=Box(Region.TracerCam);
            return new Rect(viewport.center+(r.position-new Vector2(960,540))*scale,r.size*scale);
        }
        // Resize is not a drag. Keep the requested center, even if the new
        // size needs a temporary edge clamp in Transform. The inherited threat
        // anchor can switch sides at a boundary, so compensate for that too.
        internal void Resize(Region slot,float size)
        {
            if(!Resizable(slot))return;
            Pose p=Get(slot);
            Rect box=DefaultBox(slot);
            float before=p.Size;
            float after=Bound(size,.55f,1.9f,1f);
            p.Size=after;
            var offset=Anchor(slot,box,ref before)-Anchor(slot,box,ref after);
            p.X+=offset.x;p.Y+=offset.y;
            Set(slot,p);
        }
        internal void Move(Region slot,Vector2 point,float size)
        {
            if(!Movable(slot))return;
            var p=Get(slot);p.X=p.Y=0;p.Size=size;Set(slot,p);
            var box=DefaultBox(slot);
            float scale=Get(slot).Size;
            var origin=Anchor(slot,box,ref scale);var delta=point-origin;
            p.X=delta.x;p.Y=delta.y;Set(slot,p);
            delta=Box(slot).center-origin;p.X=delta.x;p.Y=delta.y;Set(slot,p);
        }
        internal Region Pick(Vector2 cursor,Region selected,bool alerts)
        {
            Region best=Region.Free;
            float area=float.MaxValue;
            for(Region id=Region.Compass;id<Region.Count;id++){
                if(!Available(id)||id==Region.Clock)continue;
                // Hidden alert examples must not intercept a click on the ladder.
                if(!alerts && id!=selected && (id==Region.Urgent || id==Region.Stall || id==Region.Terrain || id==Region.Rotor ||
                    id==Region.Approach || id==Region.Damage || id==Region.Systems))continue;
                var r=Box(id);
                if(cursor.x<r.x || cursor.x>r.xMax || cursor.y<r.y || cursor.y>r.yMax)continue;
                if(id==Region.Weapons && (alerts || selected==Region.Damage) && Box(Region.Damage).Contains(cursor))continue;
                if(id==Region.Altitude && (alerts || selected==Region.Approach) && Box(Region.Approach).Contains(cursor))continue;
                if(id==Region.Altitude && cursor.y>Transform(id).Point(new Vector2(0,562)).y && Box(Region.Gear).Contains(cursor))continue;
                // Hit the visible rail, not an invisible rectangle covering its neighbour.
                if(!Chase && (id==Region.Fuel || id==Region.Throttle)){
                    var point=Transform(id).Local(new Rect(cursor,Vector2.zero)).position;
                    if(point.y<741 && Math.Abs(point.x-(id==Region.Fuel?727:1193))>14)continue;
                }
                if(id==selected && id!=Region.Pitch)return id;
                float size=r.width*r.height;
                if(size<area || (size==area&&id==selected)) {best=id;area=size;}
            }
            return best;
        }
        // The editor compares only persisted settings. A preview can switch
        // aircraft, layout and clock without dirtying the player's file.
        internal bool SameSettings(HudLayout other)
        {
            if(Font!=other.Font || Grid!=other.Grid || Hidden!=other.Hidden ||
                TraceEnabled!=other.TraceEnabled || Targets!=other.Targets)return false;
            for(int i=(int)Region.Compass;i<values.Length;i++){
                var a=values[i];var b=other.values[i];
                if(a.X!=b.X || a.Y!=b.Y || a.Size!=b.Size || a.Type!=b.Type)return false;
            }
            for(int i=0;i<heights.Length;i++)if(heights[i]!=other.heights[i])return false;
            return true;
        }
        internal void CopyFrom(HudLayout source){
            Array.Copy(source.values,values,values.Length);Array.Copy(source.heights,heights,heights.Length);Font=source.Font;Grid=source.Grid;
            Hidden=source.Hidden;TraceEnabled=source.TraceEnabled;Targets=source.Targets;Revision++;
        }
        internal HudLayout Duplicate(){
            var copy=new HudLayout{Chase=Chase,Wide=Wide,ShowClock=ShowClock};
            copy.CopyFrom(this);return copy;
        }

        private static string Format(float f){return f.ToString("R",CultureInfo.InvariantCulture);}
        private static bool Number(string s,out float n){
            return float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!float.IsInfinity(n)&&!float.IsNaN(n);
        }
        internal string Serialize(){
            var b=new StringBuilder("Flightview layout 1\n");
            b.AppendLine("Text "+Format(Font));
            b.AppendLine("Grid "+Grid);
            b.AppendLine("Video "+(TraceEnabled?"1":"0"));
            b.AppendLine("List "+Targets);
            if(Hidden!=Reading.None)b.AppendLine("Hidden "+(int)Hidden);
            for(Region id=Region.Compass;id<Region.Count;id++){
                var p=Get(id);
                b.AppendLine(id+" "+Format(p.X)+" "+Format(p.Y)+" "+Format(p.Size)+" "+Format(p.Type));
                WriteHeights(b,id);
            }
            return b.ToString();
        }
        internal bool Read(string content){
            using(var input=new StringReader(content)){
                if(input.ReadLine()!="Flightview layout 1")return false;
                ResetAll();
                string line;
                while((line=input.ReadLine())!=null){
                    var t=line.Split(' ');float n;
                    // "Height" is also the four-number AGL / V/S instrument in old layouts.
                    if(t.Length==4 && t[0]=="Height"){ReadHeight(t);continue;}
                    if(t.Length==2 && t[0]=="Video"){EnableTrace(t[1]=="1");continue;}
                    TargetPlacement mode;
                    if(t.Length==2 && t[0]=="List" && Enum.TryParse(t[1],out mode) && Enum.IsDefined(typeof(TargetPlacement),mode)){
                        SetTargets(mode);continue;
                    }
                    int step;
                    if(t.Length==2 && t[0]=="Hidden" && int.TryParse(t[1],out step)){HideReadings((Reading)step);continue;}
                    if(t.Length==2 && t[0]=="Grid" && int.TryParse(t[1],out step)){SetGrid(step);continue;}
                    if(t.Length==2 && t[0]=="Text" && Number(t[1],out n))SetFont(n);
                    Region id;Pose p=Pose.Standard;
                    if(t.Length!=5 || !Enum.TryParse(t[0],out id) || id<=Region.Free || id>=Region.Count)continue;
                    if(Number(t[1],out p.X)&&Number(t[2],out p.Y)&&Number(t[3],out p.Size)&&Number(t[4],out p.Type))Set(id,p);
                }
                return true;
            }
        }
        internal void Save(string path){
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllText(temp,Serialize(),new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
