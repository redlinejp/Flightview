using System;
using System.Text;
using UnityEngine;

namespace Flightview
{
    // One typographic run per independently adjustable readout. The native face
    // is measured at its capital line, so these are heights, not font point sizes.
    internal sealed partial class HudLayout
    {
        internal struct LetterRun
        {
            internal readonly string Name;
            internal readonly int Points;
            internal LetterRun(string name,int points){Name=name;Points=points;}
        }
        private static readonly LetterRun[][] runs=DefineRuns();
        private static readonly LetterRun[] chaseFuel={new LetterRun("Fuel reading",17)};
        private static readonly LetterRun[] chaseThrottle={new LetterRun("Throttle reading",17),new LetterRun("Power status",16)};
        private static LetterRun[][] DefineRuns()
        {
            var table=new LetterRun[(int)Region.Count][];
            table[(int)Region.Free]=table[(int)Region.Aircraft]=table[(int)Region.TracerCam]=new LetterRun[0];
            table[(int)Region.Compass]=new[]{new LetterRun("Heading",18)};
            table[(int)Region.Speed]=new[]{new LetterRun("Speed value",22),new LetterRun("SPEED label",20),new LetterRun("AOA and Mach",15),new LetterRun("Speed warning",17)};
            table[(int)Region.Altitude]=new[]{new LetterRun("Altitude value",22),new LetterRun("ALT label",20)};
            table[(int)Region.Fuel]=new[]{new LetterRun("Fuel caption",15)};
            table[(int)Region.Throttle]=new[]{new LetterRun("Throttle caption",15),new LetterRun("Power status",16)};
            table[(int)Region.Pitch]=new[]{new LetterRun("Pitch degrees",14)};
            table[(int)Region.Motion]=new[]{new LetterRun("G reading",17)};
            table[(int)Region.Height]=new[]{new LetterRun("AGL and climb",17)};
            table[(int)Region.Power]=new[]{new LetterRun("Fan or nozzle",15)};
            table[(int)Region.Weapons]=new[]{new LetterRun("Stores and counts",22),new LetterRun("Multi-lock",24)};
            table[(int)Region.Radar]=table[(int)Region.Map]=new[]{new LetterRun("Radar status",17),new LetterRun("Distance scale",15)};
            table[(int)Region.Threats]=new[]{new LetterRun("Threat reports",17)};
            table[(int)Region.Urgent]=new[]{new LetterRun("Warning title",18),new LetterRun("Seeker type",16)};
            table[(int)Region.Gear]=new[]{new LetterRun("Gear status",17)};
            table[(int)Region.Approach]=new[]{new LetterRun("Gear warning",17)};
            table[(int)Region.Readiness]=new[]{new LetterRun("Weapon cue",18)};
            table[(int)Region.FlightModes]=new[]{new LetterRun("Flight modes",18)};
            table[(int)Region.Stall]=new[]{new LetterRun("Stall warning",20)};
            table[(int)Region.Terrain]=new[]{new LetterRun("Terrain warning",21)};
            table[(int)Region.Rotor]=new[]{new LetterRun("RPM and VRS",18)};
            table[(int)Region.Systems]=new[]{new LetterRun("System notices",18)};
            table[(int)Region.Damage]=new[]{new LetterRun("Damage report",17)};
            table[(int)Region.Targets]=new[]{new LetterRun("List heading",20),new LetterRun("Unit names",18)};
            table[(int)Region.Clock]=new[]{new LetterRun("Time and score",22)};
            return table;
        }
        internal static LetterRun[] Runs(Region slot,bool chase)
        {
            if(chase && slot==Region.Fuel)return chaseFuel;
            if(chase && slot==Region.Throttle)return chaseThrottle;
            return runs[(int)slot];
        }

        private const int FirstPoint=14, LastPoint=24;
        private static int Key(Region slot,int points){return (int)slot*(LastPoint-FirstPoint+1)+points-FirstPoint;}
        private readonly float[] heights=new float[(int)Region.Count*(LastPoint-FirstPoint+1)];
        private static bool Supported(Region slot,int pt){
            if(!Movable(slot) || pt<FirstPoint || pt>LastPoint)return false;
            foreach(var item in runs[(int)slot])if(item.Points==pt)return true;
            return (slot==Region.Fuel||slot==Region.Throttle)&&pt==17;
        }
        internal bool HasHeight(Region slot,int pt){return Supported(slot,pt)&&heights[Key(slot,pt)]>0;}
        internal static float OutputScale {get{return Mathf.Min(Screen.width/1920f,Screen.height/1080f);}}
        private float FontGain(Region slot){return Mathf.Min(1.65f,TextScale(slot));}
        internal float Cap(Region slot,float points,float outputScale){
            int pt=(int)points;
            float custom=pt==points && pt>=FirstPoint && pt<=LastPoint ? heights[Key(slot,pt)] : 0;
            if(custom>0){
                float scale=Transform(slot).Scale;
                return Mathf.Clamp(custom*FontGain(slot)*scale,6f,48f)/scale;
            }
            float compact=Mathf.Clamp01((1f-outputScale)*3f);
            float gain=points<=15?.24f:points<=18?.16f:.08f;
            return points*.9f*(1f+compact*gain)*FontGain(slot);
        }
        internal float Height(Region slot,int points){return Cap(slot,points,OutputScale)*Transform(slot).Scale;}
        // Store the unscaled value. Instrument, inherited and global scaling still
        // apply after editing. Setting an equal height compensates for all three.
        internal void SetHeight(Region slot,int points,float target){
            if(!Supported(slot,points)||float.IsNaN(target)||float.IsInfinity(target))return;
            float scale=Transform(slot).Scale;
            heights[Key(slot,points)]=target<=0 ? 0 : Mathf.Clamp(target,6f,48f)/(scale*FontGain(slot));
            Revision++;
        }
        internal void ResetInstrument(Region slot){
            if(!Movable(slot))return;
            if(slot==Region.Motion)HideReadings(Hidden&~(Reading.G|Reading.Peak));
            if(slot==Region.Height)HideReadings(Hidden&~(Reading.AGL|Reading.Vertical));
            if(slot==Region.Speed)HideReadings(Hidden&~(Reading.Angle|Reading.Mach));
            Array.Clear(heights,Key(slot,FirstPoint),LastPoint-FirstPoint+1);
            Set(slot,Pose.Standard);
        }
        private void WriteHeights(StringBuilder b,Region slot){
            for(int i=FirstPoint;i<=LastPoint;i++){
                float n=heights[Key(slot,i)];
                if(n>0)b.AppendLine("Height "+slot+" "+i+" "+Format(n));
            }
        }
        private void ReadHeight(string[] t){
            Region id;int pt;float n;
            if(t.Length==4 && Enum.TryParse(t[1],out id)&&int.TryParse(t[2],out pt)&&Supported(id,pt)&&
               Number(t[3],out n)&&n>=1 && n<=176)heights[Key(id,pt)]=n;
        }
    }
}
