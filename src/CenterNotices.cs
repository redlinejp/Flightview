using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private readonly List<Rect> centerText=new List<Rect>(16);

        // Resolve overlaps in a common screen space. Reserve the blink-off
        // interval too, so another row never jumps into a flashing alarm.
        private struct MessageRow
        {
            internal Region Slot;
            internal string Text;
            internal Color Ink;
            internal float X,Y,Width,Points;
            internal bool Visible;
            internal Rect Frame;
        }
        private readonly List<MessageRow> noticeRows=new List<MessageRow>(24);
        private readonly List<Rect> readouts=new List<Rect>(64);
        private bool collectReadouts;
        private Rect storeBand;

        internal bool InsetVisible {private get;set;}

        private void StartReadouts()
        {
            readouts.Clear();
            storeBand=data.Widgets["weapons"].Rect;
            readouts.Add(Layout.Box(Layout.Wide?Region.Map:Region.Radar));
            readouts.Add(Layout.Box(Region.Aircraft));
            if(Layout.TraceEnabled && (Example || InsetVisible))readouts.Add(Layout.Box(Region.TracerCam));
            readouts.Add(Layout.Box(Region.Compass));
            readouts.Add(LayoutBox(Region.Speed,data.Widgets["speedFrame"].Rect));
            readouts.Add(LayoutBox(Region.Altitude,data.Widgets["altitudeFrame"].Rect));
            // Preserve the pilot's line of aim and the two vertical scales.
            readouts.Add(new Rect(937,517,46,46));
            if(Cockpit){
                readouts.Add(LayoutBox(Region.Fuel,new Rect(703,339,35,400)));
                readouts.Add(LayoutBox(Region.Throttle,new Rect(1182,339,35,400)));
            }
            collectReadouts=true;
        }

        // Skip to the far edge of each blocking line. A second pass in the
        // opposite direction keeps a stack attached when moved to a screen edge.
        private bool Slide(ref Rect rect,bool down,bool fixedLabels)
        {
            int count=(fixedLabels?readouts.Count:0)+centerText.Count;
            for(int attempt=0;attempt<=count;attempt++){
                if(rect.yMin<0 || rect.yMax>1080)return false;
                float y=rect.y;
                for(int i=0;i<count;i++){
                    Rect block=i<centerText.Count?centerText[i]:readouts[i-centerText.Count];
                    if(!rect.Overlaps(block))continue;
                    y=down?Mathf.Max(y,block.yMax+.5f):Mathf.Min(y,block.yMin-rect.height-.5f);
                }
                if(y==rect.y)return true;
                rect.y=y;
            }
            return false;
        }

        private bool Near(Rect desired,float x,bool fixedLabels,ref Rect best,ref float cost)
        {
            x=Mathf.Clamp(x,1f,1919f-desired.width);
            float dx=Mathf.Abs(x-desired.x);
            if(dx>=cost)return false;
            for(int direction=0;direction<2;direction++)
            {
                var candidate=desired;
                candidate.x=x;
                if(!Slide(ref candidate,direction==0,fixedLabels))continue;
                float moved=dx+Mathf.Abs(candidate.y-desired.y);
                if(moved<cost){cost=moved;best=candidate;}
                if(cost<.01f)return true;
            }
            return false;
        }

        private bool PlaceNotice(ref Rect desired)
        {
            desired.x=Mathf.Clamp(desired.x,1f,1919f-desired.width);
            desired.y=Mathf.Clamp(desired.y,1f,1079f-desired.height);
            Rect best=desired;
            float cost=float.MaxValue;
            for(int pass=0;pass<2;pass++)
            {
                bool fixedLabels=pass==0;
                if(Near(desired,desired.x,fixedLabels,ref best,ref cost))break;
                if(cost>Mathf.Max(46f,desired.height*1.8f)){
                    // A moved panel can take the entire column. Try its edges
                    // before allowing an alert to move across the display.
                    int count=(fixedLabels?readouts.Count:0)+centerText.Count;
                    for(int i=0;i<count;i++){
                        Rect r=i<centerText.Count?centerText[i]:readouts[i-centerText.Count];
                        if(!r.Overlaps(desired))continue;
                        Near(desired,r.xMin-desired.width-1,fixedLabels,ref best,ref cost);
                        Near(desired,r.xMax+1,fixedLabels,ref best,ref cost);
                    }
                    if(cost==float.MaxValue)
                        for(float x=1;x<1920;x+=Mathf.Max(32,desired.width*.5f))
                            Near(desired,x,fixedLabels,ref best,ref cost);
                }
                if(cost<float.MaxValue)break;
            }
            if(cost==float.MaxValue)return false;
            desired=best;
            return true;
        }

        private void Announce(Region slot,float x,float y,float width,string text,float points,Color ink,
            bool paint,int align=0,bool visible=true,string detail=null)
        {
            if(string.IsNullOrEmpty(text))return;
            Group(slot);
            float line=Measure(text,points);
            float w=Mathf.Min(width,line);
            float pivot=align==1?1:align==0?.5f:0;
            float height=CapHeight(points);
            float inkHeight=height*Mathf.Min(1f,width/Mathf.Max(1,line));
            var tr=Layout.Transform(slot);
            // Two units fit between the numeric pointer and its first tape tick.
            bool framed=slot==Region.Urgent || slot==Region.Terrain;
            float pad=framed?12f:align==0?5f:2f;
            float top=framed?9f:4f;
            float firstHeight=framed?inkHeight+18f:inkHeight+9f;
            float extent=w+pad*2, block=firstHeight, subHeight=0, subInk=0, subWidth=0;
            // Keep the missile type under its heading even when the normal
            // column is interrupted by the map, another panel or a screen edge.
            if(!string.IsNullOrEmpty(detail)){
                float length=Measure(detail,16);
                subHeight=CapHeight(16);
                subInk=subHeight*Mathf.Min(1f,width/Mathf.Max(1,length));
                block+=subInk+10;
                subWidth=Mathf.Min(width,length);
                extent=Mathf.Max(extent,subWidth+pad*2);
            }
            float span=extent-pad*2;
            x-=span*pivot;
            var area=tr.Apply(new Rect(x-pad,y-inkHeight*.5f-top,extent,block));
            if(!PlaceNotice(ref area))return;
            Rect local=tr.Local(area);
            var row=new MessageRow { Slot=slot, Text=text, Ink=ink, Points=points,
                Width=width,X=local.x+pad+(span-w)*pivot,Y=local.y+top+(inkHeight-height)*.5f,Visible=visible && paint };
            if(framed)row.Frame=new Rect(row.X-pad+2,local.y+1,w+2*pad-4,firstHeight-2);
            noticeRows.Add(row);
            if(subHeight==0){centerText.Add(area);return;}
            centerText.Add(new Rect(area.x,area.y,area.width,firstHeight*tr.Scale));
            centerText.Add(new Rect(area.x,area.y+(firstHeight+1)*tr.Scale,area.width,(subInk+9)*tr.Scale));
            row.Text=detail;row.Points=16;
            row.Frame=default(Rect);row.Visible=paint;
            row.X=local.x+pad+(span-subWidth)*pivot;
            row.Y=local.y+firstHeight+5+(subInk-subHeight)*.5f;
            noticeRows.Add(row);
        }

        private void PaintNotices()
        {
            // Higher priorities claimed space first and are composited last.
            for(int i=noticeRows.Count-1;i>=0;i--){
                var row=noticeRows[i];
                if(!row.Visible)continue;
                Group(row.Slot);
                if(row.Frame.width>0){
                    float thickness=Mathf.Max(1.6f,1.1f/(canvasScale*Layout.Transform(row.Slot).Scale));
                    StrokeRect(row.Frame,thickness,row.Ink);
                }
                Text(row.X,row.Y,row.Text,row.Points,row.Ink,row.Width);
            }
        }

        private static readonly CockpitAlerts.Position[] order={
            CockpitAlerts.Position.Terrain,CockpitAlerts.Position.Stall,CockpitAlerts.Position.Vortex,
            CockpitAlerts.Position.Rotor,CockpitAlerts.Position.Speed,CockpitAlerts.Position.Approach,
            CockpitAlerts.Position.Incoming,CockpitAlerts.Position.Threat,
            CockpitAlerts.Position.Damage,CockpitAlerts.Position.Gear,CockpitAlerts.Position.Power,
            CockpitAlerts.Position.FlightMode,CockpitAlerts.Position.Hook,CockpitAlerts.Position.Fuel,
            CockpitAlerts.Position.Propulsion,CockpitAlerts.Position.Stores,CockpitAlerts.Position.General
        };

        private readonly List<Vector2> threatSlots=new List<Vector2>(16);
        private const float ThreatWidth=249;

        // Work in the threat group's coordinates. The scope and its attached
        // list can have different scales, and either can be moved independently.
        private void PlaceThreats(int count,float row,Rect map)
        {
            threatSlots.Clear();
            if(count==0)return;
            var tr=Layout.Transform(Region.Threats);
            var limits=tr.Local(new Rect(0,0,1920,1080));
            var scope=tr.Local(Layout.Box(Layout.Wide?Region.Map:Region.Radar));
            var band=Layout.DefaultBox(Region.Threats);
            float x=band.center.x-ThreatWidth*.5f;
            bool below=band.yMin>=scope.yMax;
            bool beside=x+ThreatWidth+5<=scope.xMin || x-5>=scope.xMax;
            bool down=below || (beside && band.center.y<limits.center.y);
            float half=row*.5f;
            float y=down ? band.yMin+half+1 : Mathf.Min(map.y-54,limits.yMax-half-1);
            float step=down?row:-row;
            // Preserve the first row as contacts are added. Stop before the map,
            // including the space its power indication occupies.
            for(float cy=y;cy>=limits.yMin+half && cy<=limits.yMax-half;cy+=step){
                if(!beside && cy+half>scope.yMin && cy-half<scope.yMax)continue;
                threatSlots.Add(new Vector2(x,cy));
                if(threatSlots.Count==count)return;
            }

            // Continue beside the scope. Use the nearer edge of the open area,
            // wrap vertically and skip cells occupied by the first column.
            float pitch=ThreatWidth+13;
            bool right=scope.center.x<limits.center.x;
            for(int side=0;side<2;side++,right=!right){
                float start=right?scope.xMax+7:scope.xMin-ThreatWidth-7;
                for(float cx=start;cx>=limits.xMin+5 && cx<=limits.xMax-ThreatWidth-5;cx+=right?pitch:-pitch){
                    for(float cy=down?limits.yMin+half:limits.yMax-half;cy>=limits.yMin+half && cy<=limits.yMax-half;cy+=step){
                        bool used=false;
                        if(Mathf.Abs(cx-x)<pitch)
                            foreach(var p in threatSlots)if(p.x==x && Mathf.Abs(p.y-cy)<row-.005f){used=true;break;}
                        if(used)continue;
                        threatSlots.Add(new Vector2(cx,cy));
                        if(threatSlots.Count==count)return;
                    }
                }
            }
            // Very long lists still need space on small, highly magnified layouts.
            // Flow those rows across the open area above/below the panel.
            for(float cx=limits.xMin+6;cx<limits.xMax-ThreatWidth-5;cx+=pitch)
                for(float cy=limits.yMin+half;cy<=limits.yMax-half;cy+=row){
                    var cell=new Rect(cx-5,cy-half,ThreatWidth+10,row-.01f);
                    if(cell.Overlaps(scope))continue;
                    bool used=false;
                    foreach(var p in threatSlots)
                        if(Mathf.Abs(p.x-cx)<pitch-.01f && Mathf.Abs(p.y-cy)<row-.01f){used=true;break;}
                    if(used)continue;
                    threatSlots.Add(new Vector2(cx,cy));
                    if(threatSlots.Count==count)return;
                }
        }

        // Relative to the host's instruments. The physical text root collides with a
        // moved Flightview panel, so use the same layout for rendering and avoidance.
        private void CenterNotices(List<CockpitAlerts.Notice> notices,string cue,bool paint)
        {
            centerText.Clear();noticeRows.Clear();
            if(notices.Count==0 && !warning && string.IsNullOrEmpty(cue)){collectReadouts=false;return;}
            if(!paint)StartReadouts();
            collectReadouts=false;
            int state=0,systems=0,threats=0,gear=0,damage=0,stores=0,fuel=0,hook=0,prop=0;
            string upper=UpperWarning(notices);
            int count=0;
            foreach(var n in notices){
                if(n.Location==CockpitAlerts.Position.Threat || n.Location==CockpitAlerts.Position.Incoming)count++;
            }
            var map=data.Widgets[Layout.Wide?"wideMap":"scope"].Rect;
            Group(Region.Threats);
            float maxThreat=Mathf.Max(CapHeight(17),Mathf.Max(CapHeight(18),CapHeight(16)));
            PlaceThreats(count,Mathf.Max(26,maxThreat+11),map);
            float modeStep=Mathf.Max(32,Layout.Cap(Region.FlightModes,18,Example?HudLayout.OutputScale:canvasScale)+10);
            float systemStep=Mathf.Max(33,Layout.Cap(Region.Systems,18,Example?HudLayout.OutputScale:canvasScale)+10);
            foreach(var lane in order)
            {
                // A missile owns the headline. PULL UP keeps its separate lower
                // position even when that headline changes or goes dark.
                if(lane==CockpitAlerts.Position.Incoming && upper!=null)
                    Announce(Region.Urgent,960,448,246,upper,18,upper=="CAUTION"?Caution:Alert,
                        paint,0,showWarning,warning?warningTypeLine:null);
                // Keep the central launch cue ahead of persistent status and the log.
                if(lane==CockpitAlerts.Position.Damage && !string.IsNullOrEmpty(cue))
                {
                    bool ready=cue.StartsWith("SHOOT",StringComparison.Ordinal);
                    var w=data.Widgets[laserHint?"laserCue":"releaseInfo"];
                    Announce(Region.Readiness,w.Rect.center.x,w.Rect.center.y,248,cue,w.Points,
                        ready?Alert:Green,paint,0,!string.IsNullOrEmpty(visibleHint));
                }
                foreach(var n in notices)
                {
                    if(n.Location!=lane)continue;
                    switch(n.Location)
                    {
                        case CockpitAlerts.Position.Damage:
                            Announce(Region.Damage,1698,853-29*damage++,314,n.Text,17,n.Color,paint);break;
                        case CockpitAlerts.Position.Hook:
                            Announce(Region.Approach,1220,436-29*hook++,207,n.Text,17,n.Color,paint,-1);break;
                        case CockpitAlerts.Position.Fuel:
                            if(Cockpit)Announce(Region.Fuel,729,780+30*fuel++,282,n.Text,15,n.Color,paint);
                            else Announce(Region.Fuel,700,646+30*fuel++,282,n.Text,17,n.Color,paint,1);
                            break;
                        case CockpitAlerts.Position.Propulsion:
                            Announce(Region.Rotor,1408,348-33*prop++,278,n.Text,18,n.Color,paint);break;
                        case CockpitAlerts.Position.Stores:
                            Announce(Region.Weapons,storeBand.center.x,storeBand.y-22-34*stores++,325,n.Text,22,n.Color,paint);break;
                        case CockpitAlerts.Position.FlightMode:
                            Announce(Region.FlightModes,960,241+state++*modeStep,340,n.Text,18,n.Color,paint);break;
                        case CockpitAlerts.Position.Speed:
                            Announce(Region.Speed,700,468,134,n.Text,17,n.Color,paint,1);break;
                        case CockpitAlerts.Position.Power:
                            if(Cockpit)Announce(Region.Throttle,1191,780,175,n.Text,16,n.Color,paint);
                            else Announce(Region.Throttle,1219,646,159,n.Text,16,n.Color,paint,-1);
                            break;
                        case CockpitAlerts.Position.Gear:
                            Announce(Region.Gear,1219,580+gear++*23,179,n.Text,17,n.Color,paint,-1);break;
                        case CockpitAlerts.Position.Approach:
                            Announce(Region.Approach,1220,468,134,n.Text,17,n.Color,paint,-1);break;
                        case CockpitAlerts.Position.Stall:
                            Announce(Region.Stall,960,589,105,n.Text,20,n.Color,paint);break;
                        case CockpitAlerts.Position.Terrain:
                            Announce(Region.Terrain,960,632,158,n.Text,21,n.Color,paint);break;
                        case CockpitAlerts.Position.Rotor:
                            Announce(Region.Rotor,1408,348,185,n.Text,18,n.Color,paint);break;
                        case CockpitAlerts.Position.Vortex:
                            Announce(Region.Rotor,1408,315,185,n.Text,18,n.Color,paint);break;
                        case CockpitAlerts.Position.Incoming:
                        case CockpitAlerts.Position.Threat:
                            if(threats<threatSlots.Count){
                                var p=threatSlots[threats++];
                                Announce(Region.Threats,p.x+ThreatWidth*.5f,p.y,ThreatWidth,n.Text,17,n.Color,paint);
                            }
                            break;
                        default:
                            Announce(Region.Systems,960,201-systemStep*systems++,425,n.Text,18,n.Color,paint);
                            break;
                    }
                }
            }
            Group(Region.Free);
        }
    }
}
