using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private struct TargetLine
        {
            internal readonly string Name;
            internal readonly bool Confirmed,Enemy;
            internal TargetLine(string name,bool confirmed,bool enemy=true){Name=name;Confirmed=confirmed;Enemy=enemy;}
            internal Color Tint(bool alternate)
            {
                return Confirmed?HudTheme.Alert:alternate && Enemy?EnemyColors.Amber:HudTheme.Ink;
            }
        }
        internal readonly List<Rect> FeedPixels=new List<Rect>(5);
        private readonly List<TargetLine> targetLines=new List<TargetLine>(16);
        private readonly HashSet<Unit> designated=new HashSet<Unit>(),confirmed=new HashSet<Unit>();
        private readonly List<Rect> feedAreas=new List<Rect>(5);
        private readonly List<Rect> listCells=new List<Rect>(24);
        private string moreText,compactTitle;
        private int moreCount;
        private bool HasList {get{return Layout.Targets!=TargetPlacement.Hidden && targetLines.Count>0;}}

        private void ReadRoster(Aircraft plane,Vector2 origin)
        {
            targetLines.Clear();
            feedAreas.Clear();
            // The lock cue also needs this snapshot when the list is hidden.
            bool labels=Layout.Targets!=TargetPlacement.Hidden;
            ReadAssignments(plane,labels);
            if(!labels)return;
            if(Layout.Targets==TargetPlacement.Follow)
                foreach(var r in FeedPixels)feedAreas.Add(new Rect((r.position-origin)/canvasScale,r.size/canvasScale));
        }

        // Markers and the optional list use the same identities and confirmation
        // source. Looking up a pilot's selection alone never implies a lock.
        private void ReadAssignments(Aircraft plane,bool labels)
        {
            designated.Clear();
            confirmed.Clear();
            if(!plane || !plane.weaponManager)return;
            var manager=plane.weaponManager;
            var station=manager.currentWeaponStation;
            var order=manager.GetTargetList();
            if(order==null || order.Count==0)return;
            var mode=FlightviewPlugin.Instance.Targeting;
            bool owns=mode.Owns(plane,station) && !mode.NativeMapActive;
            // This is the game's actual designation order, also used by the
            // flight selector. Duplicate vehicle types are distinct assignments.
            for(int i=0;i<order.Count;i++){
                var unit=order[i];
                if(!unit || unit.disabled || unit==plane || !designated.Add(unit))continue;
                Seeker cursor;
                bool locked=owns ? mode.ConfirmedLock(unit) :
                    (seekers.TryGetValue(unit,out cursor) && cursor.Assignment==null &&
                     cursor.Seen==worldFrame && cursor.Locked);
                if(!owns && !locked)locked=WeaponCues.RocketReady(plane,station,unit);
                if(locked)confirmed.Add(unit);
                if(!labels)continue;
                string label=unit.unitName;
                if(string.IsNullOrWhiteSpace(label) && unit.definition)label=unit.definition.unitName;
                if(string.IsNullOrWhiteSpace(label))label="UNKNOWN";
                targetLines.Add(new TargetLine(label,locked,DynamicMap.GetFactionMode(unit.NetworkHQ)==FactionMode.Enemy));
            }
        }

        private static bool Across(Rect panel,float x,float width)
        {
            return x<panel.xMax && x+width>panel.xMin;
        }

        // Use HUD coordinates for the feed, the independently moved radar
        // and other warnings. Following the chat never edits the saved pose.
        private float ListTop(float x,float width,float y,float gap,float band)
        {
            for(int pass=0;pass<feedAreas.Count;pass++){
                float before=y;
                foreach(var area in feedAreas)
                    if(Across(area,x,width) && area.yMin<y+band && area.yMax+gap>y)
                        y=area.yMax+gap;
                if(y==before)break;
            }
            return y;
        }

        private float ListBottom(float x,float width,float top,float gap)
        {
            float limit=1077;
            if(Cockpit){
                var ladder=Layout.Box(Region.Pitch);
                if(Across(ladder,x,width) && ladder.yMax>top)limit=ladder.yMin-gap;
            }
            ConstrainColumn(readouts,x,width,top,gap,ref limit);
            ConstrainColumn(centerText,x,width,top,gap,ref limit);
            ConstrainColumn(feedAreas,x,width,top,gap,ref limit);
            return limit;
        }
        private static void ConstrainColumn(List<Rect> blocks,float x,float width,float top,float gap,ref float bottom)
        {
            foreach(var b in blocks)
                if(Across(b,x,width) && b.yMax>top)
                    bottom=Mathf.Min(bottom,b.yMin-gap);
        }

        private void DrawTargetList()
        {
            listCells.Clear();
            if(!HasList)return;
            Group(Region.Targets);
            var tr=Layout.Transform(Region.Targets);
            var home=Layout.Box(Region.Targets);
            float cap=CapHeight(18),title=CapHeight(20),gap=10f*tr.Scale;
            float row=(cap+8)*tr.Scale,head=(title+14)*tr.Scale;
            float left=home.x,width=home.width;
            float band=Mathf.Max(home.height,head+row);
            float top=ListTop(left,width,home.y,gap,band);
            float bottom=ListBottom(left,width,top,gap);
            // A very tall message history can meet the expanded map. Only in
            // that case, try the open space beside the history, above the tape.
            float ceiling=1077;
            if(bottom-top<head+row && feedAreas.Count!=0 && top>home.y){
                float side=left;
                foreach(var area in feedAreas)
                    if(Across(area,left,width) && area.yMax+gap>home.y)side=Mathf.Max(side,area.xMax+gap);
                if(side<=left || side+width>1919)return;
                left=side;
                ceiling=Mathf.Min(310,Layout.Box(Region.Compass).y-gap);
                top=ListTop(left,width,home.y,gap,head+row);
                bottom=Mathf.Min(ceiling,ListBottom(left,width,top,gap));
            }
            if(bottom-top<head+row)return;
            // Keep a predictable first column and flow long salvos downwards
            // before using a second column. Never cover the aiming point.
            float second=left+width+gap;
            int firstCount=Mathf.Max(1,Mathf.FloorToInt((bottom-top-head)/row));
            int extra=0;
            if(targetLines.Count>firstCount && second+width<=1919)
                extra=Mathf.Max(0,Mathf.FloorToInt((Mathf.Min(ceiling,ListBottom(second,width,top,gap))-top-head)/row));
            listCells.Add(new Rect(left,top,width,head));
            int limit=Mathf.Min(targetLines.Count,firstCount+extra);
            for(int i=0;i<limit;i++){
                bool next=i>=firstCount;
                listCells.Add(new Rect(next?second:left,top+head+row*(next?i-firstCount:i),width,row));
            }
            // Always show the primary. When only one name fits, the count
            // shares the heading instead of taking the primary's only row.
            bool overflow=limit<targetLines.Count;
            int missing=overflow ? targetLines.Count-limit+(limit>1?1:0) : 0;
            if(moreCount!=missing){
                moreCount=missing;moreText=missing==0?null:"+"+missing+" more";
                compactTitle=missing==0?null:"Target:   "+moreText;
            }
            var box=tr.Local(listCells[0]);
            string titleText=overflow && limit==1?compactTitle:"Target:";
            float span=Mathf.Min(box.width,Measure(titleText,20));
            Text(box.x,box.y,titleText,20,Green,box.width);
            Sprite("solid",new Rect(box.x,box.y+title+6,span,1.7f),Tint(Green,.82f));
            for(int i=0;i<limit;i++){
                var local=tr.Local(listCells[i+1]);
                var entry=targetLines[i];
                if(i>0 && i==limit-1 && overflow)Text(local.x,local.y,moreText,18,Green,local.width);
                else Text(local.x,local.y,entry.Name,18,entry.Tint((PreviewPlan??DisplayPlan).AlternateEnemyColors),local.width);
            }
        }
    }
}
