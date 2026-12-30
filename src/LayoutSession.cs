using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    // Changes in the options page are a private draft until the save succeeds.
    internal sealed class LayoutSession
    {
        private readonly HudLayout active;
        internal readonly HudLayout Draft;
        internal Region Selected=Region.Speed;
        internal bool PreviewClock,ShowAlerts;
        private readonly List<HudLayout> undo=new List<HudLayout>();
        private Vector2 cursor0,center0;
        private float size0,radial0;
        private bool dragging,stretching;
        internal LayoutSession(HudLayout initial,bool clock){
            active=initial;Draft=active.Duplicate();
            PreviewClock=clock;Draft.ShowClock=clock;Draft.Chase=Draft.Wide=false;
        }
        internal bool Available(Region id){return Draft.Available(id) && (id!=Region.Clock||PreviewClock);}
        internal bool Dirty {get{return !Draft.SameSettings(active);}}
        internal void Snapshot(){
            if(undo.Count>=48) undo.RemoveAt(0);
            undo.Add(Draft.Duplicate());
        }
        internal bool CanUndo {get{return undo.Count>0;}}
        private void SelectAvailable(){
            if(!Available(Selected)){Selected=Region.Speed;runIndex=0;}
        }
        internal void ToggleReading(Reading item){
            End();Snapshot();
            var hidden=Draft.Hidden;
            Draft.HideReadings(item==Reading.All ? (hidden==Reading.All?Reading.None:Reading.All) : hidden^item);
            SelectAvailable();
        }
        internal void CycleTargets(){
            PlaceTargets(Draft.Targets==TargetPlacement.Follow?TargetPlacement.Fixed:
                Draft.Targets==TargetPlacement.Fixed?TargetPlacement.Hidden:TargetPlacement.Follow);
        }
        internal void PlaceTargets(TargetPlacement placement){
            End();
            if(Draft.Targets!=placement){Snapshot();Draft.SetTargets(placement);}
            if(Draft.Available(Region.Targets)){Selected=Region.Targets;runIndex=0;}
            else SelectAvailable();
        }
        internal void ToggleTrace(){
            End();Snapshot();
            Draft.EnableTrace(!Draft.TraceEnabled);
            if(Draft.TraceEnabled){Selected=Region.TracerCam;runIndex=0;}
            else SelectAvailable();
        }
        internal void Undo(){
            End();
            if(!CanUndo)return;
            Draft.CopyFrom(undo[undo.Count-1]);undo.RemoveAt(undo.Count-1);SelectAvailable();
        }
        internal void Restore(bool all){
            End();Snapshot();
            if(all){Draft.ResetAll();SelectAvailable();}
            else Draft.ResetInstrument(Selected);
        }
        internal void Revert(){End();Draft.CopyFrom(active);undo.Clear();SelectAvailable();}
        internal void Commit(string path){End();Draft.Save(path);active.CopyFrom(Draft);undo.Clear();}
        internal void View(bool chase,bool expanded){
            End();runIndex=0;Draft.Chase=chase;Draft.Wide=expanded;
            if(!Available(Selected))Selected=Selected==Region.Map?Region.Radar:Selected==Region.Radar?Region.Map:Region.Speed;
        }
        internal void Browse(int step){
            End();runIndex=0;
            do{
                int i=(int)Selected+step;
                if(i<1)i=(int)Region.Count-1;
                if(i>=(int)Region.Count)i=1;
                Selected=(Region)i;
            }while(!Available(Selected));
        }
        internal void Nudge(int x,int y){
            if(!HudLayout.Movable(Selected))return;
            Snapshot();Draft.Move(Selected,Draft.Box(Selected).center+new Vector2(x,y),Draft.Get(Selected).Size);
        }
        internal void Change(int channel,float value){
            var p=Draft.Get(Selected);
            if(channel==2)Draft.SetFont(value);
            else if(channel==1){
                if(!HudLayout.Info(Selected).HasType)return;
                p.Type=value;Draft.Set(Selected,p);
            }else if(HudLayout.Resizable(Selected)) Draft.Resize(Selected,value);
        }
        private int runIndex;
        internal HudLayout.LetterRun[] Runs {get{return HudLayout.Runs(Selected,Draft.Chase);}}
        internal HudLayout.LetterRun Run {
            get {var list=Runs;return list.Length==0 ? default(HudLayout.LetterRun) : list[runIndex%list.Length];}
        }
        internal void BrowseText(int step){
            End();
            var count=Runs.Length;
            if(count>0)runIndex=(runIndex+count+step)%count;
        }
        internal void AdjustHeight(int direction){
            End();
            int pt=Run.Points;
            if(pt==0 || (direction==0 && !Draft.HasHeight(Selected,pt)))return;
            float old=Draft.Height(Selected,pt);
            float target=direction==0?0:direction>0?Mathf.FloorToInt(old+.001f)+1:Mathf.CeilToInt(old-.001f)-1;
            if(direction!=0 && Mathf.Abs(Mathf.Clamp(target,6,48)-old)<.001f)return;
            Snapshot();Draft.SetHeight(Selected,pt,target);
        }
        internal void CycleGrid(){
            int g=Draft.Grid;
            SetGrid(g==0?5:g==5?10:g==10?20:0);
        }
        internal void SetGrid(int value){
            End();
            if(Draft.Grid==value)return;
            Snapshot();Draft.SetGrid(value);
        }
        internal bool Adjusting {get{return dragging && moved;}}
        private static float SnapAxis(float value,float half,float limit,int step){
            float min=Mathf.CeilToInt((half-.0001f)/step)*step;
            float max=Mathf.FloorToInt((limit-half+.0001f)/step)*step;
            if(max<min)return limit*.5f;
            return Mathf.Clamp(Mathf.Round(value/step)*step,min,max);
        }
        private Vector2 Snap(Vector2 center){
            int step=Draft.Grid;
            if(step==0)return center;
            var pad=Draft.Box(Selected).size*.5f;
            return new Vector2(SnapAxis(center.x,pad.x,1920,step),SnapAxis(center.y,pad.y,1080,step));
        }
        internal static Rect Handle(Rect box){return new Rect(box.xMax-13,box.yMax-13,26,26);}
        internal void Begin(Vector2 cursor){
            End();
            var bounds=Draft.Box(Selected);
            stretching=HudLayout.Resizable(Selected) && Handle(bounds).Contains(cursor);
            if(!stretching){
                var id=PreviewClock && Draft.Box(Region.Clock).Contains(cursor)?Region.Clock:Draft.Pick(cursor,Selected,ShowAlerts);
                if(id==Region.Free)return;
                if(Selected!=id)runIndex=0;
                Selected=id;
                bounds=Draft.Box(id);
            }
            if(!HudLayout.Movable(Selected))return;
            dragging=true;
            cursor0=cursor;
            center0=bounds.center;
            size0=Draft.Get(Selected).Size;
            radial0=Mathf.Max(1,(cursor-center0).magnitude);
        }
        private bool moved;
        internal void Drag(Vector2 cursor){
            if(!dragging)return;
            if(!moved){if((cursor-cursor0).magnitude<1)return;Snapshot();moved=true;}
            if(stretching) Draft.Resize(Selected,size0*(cursor-center0).magnitude/radial0);
            else Draft.Move(Selected,Snap(center0+(cursor-cursor0)),size0);
        }
        internal void End(){dragging=stretching=moved=false;}
    }
}
