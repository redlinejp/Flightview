using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private Matrix4x4 instrumentMatrix;
        private Region currentGroup;
        private HudLayout custom;
        private HudLayout Layout {get{return custom??data.Layout;}}
        private bool Example {get{return custom!=null;}}
        private bool laserHint;
        private readonly List<Rect> localBlockers=new List<Rect>(24);
        private readonly List<Rect> rungMarks=new List<Rect>(96);
        private void Group(Region group)
        {
            currentGroup=group;
            GUI.matrix=group==Region.Free?instrumentMatrix:instrumentMatrix*Layout.Transform(group).Matrix;
        }
        private Rect LayoutBox(Region id,Rect slot){return Layout.Transform(id).Apply(slot);}
        private void SetLayoutMode()
        {
            currentGroup=Region.Weapons;
            Layout.WeaponSpacing=Mathf.Max(28,CapHeight(22)+6);
            Layout.WeaponLines=rows.Count;
            currentGroup=Region.Free;
            if(!Example){
                Layout.Chase=!Cockpit;
                Layout.Wide=radarMode!=0 && HasChart();
            }
        }

        // Keep sampling even while hidden, so a pilot can turn the peak back on
        // in the same flight. Reformat only on a new sample or visibility change.
        private struct GSample
        {
            private readonly bool valid;
            private readonly float load,peak;
            private Reading masked;
            private string text;
            internal GSample(float current,float maximum) : this(){
                valid=true;load=current;peak=maximum;masked=Reading.G|Reading.Peak;
            }
            internal string Label(Reading hidden){
                if(!valid)return null;
                var omit=hidden&(Reading.G|Reading.Peak);
                if(omit!=masked){
                    masked=omit;
                    if(omit==Reading.None)text=string.Format("G {0:F1}  [{1:F1}]",load,peak);
                    else if(omit==Reading.G)text=string.Format("PEAK G {0:F1}",peak);
                    else if(omit==Reading.Peak)text=string.Format("G {0:F1}",load);
                    else text=null;
                }
                return text;
            }
        }

        private string lastAlpha,lastMach,alphaLabel,machLabel;
        private Color alphaInk,machInk;
        private void UpdateAirData(string angle,Color angleInk,string mach,Color speedInk)
        {
            if (angle!=lastAlpha)
            {
                lastAlpha=angle;
                // The stock HUD face has no alpha or degree character.
                alphaLabel=string.IsNullOrEmpty(angle) ? null : "AOA "+angle.TrimEnd('°');
            }
            if (mach!=lastMach)
            {
                lastMach=mach;
                machLabel=string.IsNullOrEmpty(mach) ? null : "M "+mach;
            }
            alphaInk=angleInk; machInk=speedInk;
        }

        // Reserve the map edge only while it shares this line. Work in
        // instrument coordinates so moving or scaling either group still works.
        private float LeftReadoutWidth(float right, float y, float height, float limit)
        {
            if (!Layout.Wide) return limit;
            var map=Layout.Transform(Region.Map).Apply(data.Widgets["wideMap"].Rect);
            var column=Layout.Transform(currentGroup);
            var edge=column.Point(new Vector2(right,y));
            if (edge.y>=map.yMax || edge.y+height*column.Scale<=map.yMin) return limit;
            float free=(edge.x-map.xMax-7f)/column.Scale;
            // A user can deliberately place a group on the map. Never
            // collapse the digits or move the group away from their anchor.
            return free>=80 ? Mathf.Min(limit,free) : limit;
        }

        // The incoming pulse belongs to Flightview's instruments only. The host
        // owns sight, IFF, lock, damage and countermeasure semantics.
        private bool PulseRed {get{return !Example && warning && showWarning;}}
        private Color InstrumentInk {get{return PulseRed?Alert:Green;}}
        private Color FuelInk {get{return fuelFraction>=.5f?InstrumentInk:fuelColor;}}
        private string UpperWarning(List<CockpitAlerts.Notice> notices)
        {
            if(warning)return "MISSILE ALERT";
            foreach(var n in notices)
                if(n.Location==CockpitAlerts.Position.Terrain)return n.Severe?"WARNING":"CAUTION";
            return null;
        }
        private void AdvanceWarnings(List<CockpitAlerts.Notice> notices)
        {
            // Call before the scope so there is no one-frame color mismatch.
            float delta=messageFrame==Time.frameCount ? 0:Time.deltaTime;
            showWarning=warningBlink.Advance(UpperWarning(notices),delta);
        }

        private void DisplayFixed(Aircraft plane,Transform attitude,float heading,float throttle,
            bool showTopLeft,List<CockpitAlerts.Notice> notices,string weaponHint)
        {
            Layout.ShowClock=showTopLeft;
            if(HasList || notices.Count>0 || warning || !string.IsNullOrEmpty(weaponHint))StartReadouts();
            var speedBox=data.Widgets["speedFrame"].Rect;
            var altBox=data.Widgets["altitudeFrame"].Rect;
            float speedColumn=speedBox.xMax,altitudeColumn=altBox.xMin;
            float upperRow=altBox.yMax+52,lowerRow=upperRow+25;
            Group(Region.Speed);
            ReadoutFrame("speedFrame");
            SlotText("speed",speed);
            var speedTitle=data.Widgets["speedTitle"];
            Text(speedTitle.Rect.x,speedTitle.Rect.y,"SPEED",speedTitle.Points,InstrumentInk,102);
            if(Cockpit)Tape("airspeedTicks",tapeSpeed,false);
            // Split the speed details when the map uses part of their row.
            const float points=15f;
            float labelY=speedBox.yMax+24f-CapHeight(points)*.5f;
            float machWidth=Layout.Shows(Reading.Mach)?Measure(machLabel,points):0;
            float angleWidth=Layout.Shows(Reading.Angle)?Measure(alphaLabel,points):0;
            float gap=(machWidth>0 && angleWidth>0) ? 10f : 0f;
            float available=LeftReadoutWidth(speedColumn,labelY,CapHeight(points),151f);
            if(gap>0 && available<145f)
            {
                // Keep both baselines fixed while the sign or digit count changes.
                float ceiling=18f/CapHeight(points);
                angleWidth=Mathf.Min(available,angleWidth*Mathf.Min(1f,ceiling));
                machWidth=Mathf.Min(available,machWidth*Mathf.Min(1f,ceiling));
                Text(speedColumn-angleWidth,labelY-11f,alphaLabel,points,PulseRed?Alert:alphaInk,angleWidth);
                Text(speedColumn-machWidth,labelY+11f,machLabel,points,PulseRed?Alert:machInk,machWidth);
            }
            else
            {
                float fit=Mathf.Min(1f,(available-gap)/Mathf.Max(1f,machWidth+angleWidth));
                machWidth*=fit; angleWidth*=fit;
                float mx=speedColumn-machWidth;
                if (angleWidth>0) Text(mx-gap-angleWidth,labelY,alphaLabel,points,PulseRed?Alert:alphaInk,angleWidth);
                if (machWidth>0) Text(mx,labelY,machLabel,points,PulseRed?Alert:machInk,machWidth);
            }
            Group(Region.Altitude);
            ReadoutFrame("altitudeFrame");
            SlotText("altitude",altitude);
            var altTitle=data.Widgets["altitudeTitle"];
            Text(altTitle.Rect.x,altTitle.Rect.y,"ALT",altTitle.Points,InstrumentInk,96);
            if(Cockpit)Tape("altimeterTicks",tapeAltitude,true);

            int percent=Mathf.RoundToInt(throttle*100f);
            if(percent!=chaseThrottlePercent){
                chaseThrottlePercent=percent;
                chaseThrottle="THR "+percent+"%";
            }
            var pitch=data.Widgets["attitude"].Rect;
            if(Cockpit){
                Group(Region.Height);
                float sep=Mathf.Max(25,CapHeight(17)+5);
                if(Layout.Shows(Reading.AGL))Text(altitudeColumn,upperRow,terrainReading,17,InstrumentInk,196);
                if(Layout.Shows(Reading.Vertical))Text(altitudeColumn,upperRow+sep,verticalSpeedReading,17,InstrumentInk,196);
                Group(Region.Motion);
                string gReading=gSample.Label(Layout.Hidden);
                if(gReading!=null){
                    float width=LeftReadoutWidth(speedColumn,lowerRow,CapHeight(17),170);
                    Text(speedColumn-Mathf.Min(width,Measure(gReading,17)),lowerRow,gReading,17,InstrumentInk,width);
                }
            }
            Group(Region.Fuel);
            if(Cockpit)DrawLevelGauge(pitch.xMin,pitch,true,fuelFraction,FuelInk,chaseFuel);
            else{
                float width=LeftReadoutWidth(speedColumn,upperRow,CapHeight(17),156);
                Text(speedColumn-Mathf.Min(width,Measure(chaseFuel,17)),upperRow,chaseFuel,17,FuelInk,width);
            }
            Group(Region.Throttle);
            if(Cockpit)DrawLevelGauge(pitch.xMax,pitch,false,throttle,InstrumentInk,chaseThrottle);
            else Text(altitudeColumn,upperRow,chaseThrottle,17,InstrumentInk,156);

            if(showTopLeft){
                Group(Region.Clock);
                Rect panel=data.Widgets["flightTime"].Rect;
                Stat(panel.x,panel.y,"TIME",clock);
                if(score!=null)Stat(panel.x,panel.y+Mathf.Max(35,CapHeight(22)+5),"SCORE",score);
            }
            Group(Region.Weapons);
            if(Example||ShowStores)DrawStores(plane);
            Group(Region.Power);
            if(Example)DrawFanGauge(.64f,0);
            bool power=Example || DrawPropulsion(plane);
            // Text reserves its own measured width. Reserve just the gauge
            // face here so the gear prompt keeps the opposite SPEED margin.
            if(collectReadouts && power)readouts.Add(LayoutBox(Region.Power,new Rect(1360,377,96,104)));
            Group(Region.Compass);
            DrawCompass(heading);
            float delta=messageFrame==Time.frameCount ? 0:Time.deltaTime;
            messageFrame=Time.frameCount;
            bool shoot=weaponHint!=null && weaponHint.StartsWith("SHOOT",StringComparison.Ordinal);
            visibleHint=weaponBlink.Advance(shoot ? null:weaponHint,HudMotion.WeaponInterval,delta)||shoot||Example ? weaponHint:null;
            CenterNotices(notices,weaponHint,true);
            if(Cockpit)Attitude(attitude,null);
            DrawTargetList();
            PaintNotices();
            Group(Region.Free);
        }

        private void Attitude(Transform attitude,List<Rect> reservations)
        {
            Group(Region.Pitch);
            var projection=Layout.Transform(Region.Pitch);
            var bounds=data.Widgets["attitude"].Rect;
            localBlockers.Clear();
            foreach(var r in centerText)localBlockers.Add(projection.Local(r));
            rungMarks.Clear();
            PitchLadder.Draw(attitude,canvasScale*projection.Scale,bounds,InstrumentInk,Measure,
                reservations==null ? (Action<float,float,string,float,Color>)PrintDegree : null,
                reservations==null ? null:rungMarks,localBlockers,CapHeight(14));
            if(reservations!=null)foreach(var r in rungMarks)reservations.Add(projection.Apply(r));
        }

        private void PrintDegree(float x,float y,string label,float size,Color c){Text(x,y,label,size,c);}
    }
}
