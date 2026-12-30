using System;
using System.Globalization;

namespace Flightview
{
    // Internally in metres and seconds. The editor changes distances by half
    // kilometres and hold times by tenths. No relationship between stops such
    // as "middle = twice near" is needed for the projection or the timers.
    internal struct ZoomStops
    {
        internal readonly float Near, Middle, Far, Wait;
        internal ZoomStops(float near,float middle,float far,float wait)
        {
            Near=near;
            Middle=middle;
            Far=far;
            Wait=wait;
        }
        internal bool Same(ZoomStops b)
        {
            return SameRanges(b) && Wait==b.Wait;
        }
        internal bool SameRanges(ZoomStops b)
        {
            return Near==b.Near && Middle==b.Middle && Far==b.Far;
        }
        internal float Fit(float needed)
        {
            return needed<.94f*Near ? Near : needed<.94f*Middle ? Middle : Far;
        }
        internal int Value(int index)
        {
            if(index==3)return (int)Math.Round(Wait*10);
            return (int)((index==0 ? Near : index==1 ? Middle : Far)/500);
        }
        internal int Min(int index)
        {
            return index==3 ? 0 : index==0 ? 1 : Value(index-1)+1;
        }
        internal int Max(int index,bool map)
        {
            return index==3 ? 100 : index==2 ? (map ? 512 : 128) : Value(index+1)-1;
        }
        internal ZoomStops With(int index,int value,bool map)
        {
            value=Math.Max(Min(index),Math.Min(Max(index,map),value));
            return new ZoomStops(index==0?value*500:Near,index==1?value*500:Middle,
                index==2?value*500:Far,index==3?value/10f:Wait);
        }
        internal static ZoomStops Read(float near,float middle,float far,float wait,bool map)
        {
            var prior=map?ScopePlan.Defaults.Region:ScopePlan.Defaults.Radar;
            if(!(wait>=0 && wait<=10))wait=prior.Wait;
            wait=(float)Math.Round(wait*10)/10f;
            // A crossed or nonfinite triple must never break the radar.
            near=500*(float)Math.Round(near*2);
            middle=500*(float)Math.Round(middle*2);
            far=500*(float)Math.Round(far*2);
            if(!(near>=500 && middle>near && far>middle && far<=(map?256000:64000)))
                return new ZoomStops(prior.Near,prior.Middle,prior.Far,wait);
            return new ZoomStops(near,middle,far,wait);
        }
    }

    internal enum LockEffect { ShockwaveSpin, ShockwaveDiamondOnly, Off }

    internal sealed class ScopePlan
    {
        internal static readonly ScopePlan Defaults=new ScopePlan(
            new ZoomStops(2000,4000,8000,2),new ZoomStops(8000,16000,32000,2),true);
        internal readonly ZoomStops Radar,Region;
        internal readonly bool NativeIcons,AlternateEnemyColors;
        internal readonly LockEffect Effect;
        internal ScopePlan(ZoomStops radar,ZoomStops region,bool nativeIcons,bool alternateEnemyColors=true,
            LockEffect effect=LockEffect.ShockwaveSpin)
        {
            Radar=radar;
            Region=region;
            NativeIcons=nativeIcons;
            AlternateEnemyColors=alternateEnemyColors;
            Effect=effect;
        }
        internal bool SameRadar(ScopePlan other)
        {
            return Radar.Same(other.Radar) && Region.Same(other.Region) && NativeIcons==other.NativeIcons;
        }
        internal bool SameFeedback(ScopePlan other)
        {
            return AlternateEnemyColors==other.AlternateEnemyColors && Effect==other.Effect;
        }
        internal bool Same(ScopePlan other) { return SameRadar(other) && SameFeedback(other); }
        internal ScopePlan WithFeedback(bool alternate,LockEffect effect)
        {
            return new ScopePlan(Radar,Region,NativeIcons,alternate,effect);
        }
        internal ScopePlan With(bool map,int index,int value)
        {
            return map ? new ScopePlan(Radar,Region.With(index,value,true),NativeIcons,AlternateEnemyColors,Effect)
                : new ScopePlan(Radar.With(index,value,false),Region,NativeIcons,AlternateEnemyColors,Effect);
        }
    }

    // Display only. Horizontal distances are in metres. Compact ownship is
    // two thirds of the way down the box; the regional view is north-up.
    internal struct ScopeDemand
    {
        private readonly ScopePlan plan;
        internal ScopePlan Plan {get{return plan??ScopePlan.Defaults;}}
        internal ScopeDemand(ScopePlan value)
        {
            plan=value;
            compact=regional=0;
        }
        private float compact, regional;
        internal float Radar { get {return compact>0 ? compact : Plan.Radar.Far;} }
        internal float Region
        {
            get {
                // Leave the regional view an overview when nothing is selected.
                // Let the radar's widest band request an overview without
                // misinterpreting its user-selected range as a distant contact.
                var map=Plan.Region;
                return Math.Max(map.Fit(regional),Radar==Plan.Radar.Far ? map.Middle : map.Near);
            }
        }
        private static bool Finite(float a){return !float.IsNaN(a) && !float.IsInfinity(a);}
        internal void Objective(float east,float north)
        {
            if(!Finite(east) || !Finite(north))return;
            regional=Math.Max(regional,Math.Max(Math.Abs(east),Math.Abs(north)));
        }
        internal void Track(float east,float north,float right,float forward,bool marked,bool threat,bool objective)
        {
            if((!marked && !threat && !objective) || !Finite(east) || !Finite(north))return;
            if(marked || objective)Objective(east,north);
            if((!marked && !threat) || !Finite(right) || !Finite(forward))return;
            // A track beyond the widest radar cannot be brought inside by
            // zooming. Keep the nearby fight legible and leave it to the map.
            float need=HudMotion.Need(right,forward);
            if(need>=Plan.Radar.Far)return;
            compact=Math.Max(compact,Plan.Radar.Fit(need));
            if(threat)Objective(east,north);
        }
    }

    internal struct ScopeRange
    {
        // Time each threshold separately. A track that spent 1.98 s inside
        // 4 km and just reached 2 km cannot jump straight to the closest step.
        private struct Band
        {
            internal float Step;
            internal HudMotion.Zoom Zoom;
            private double nearAge, middleAge;

            internal void Reset(float extent)
            {
                Step=Zoom.Value=extent;
                nearAge=middleAge=-1;
            }

            internal void Advance(float want,ZoomStops stops,float dt)
            {
                // A new clear sample says nothing about the preceding frame.
                // Credit only intervals between two clear observations. When a
                // timer expires mid-frame, animate only its remaining fraction.
                nearAge=Age(nearAge,want<=stops.Near,dt,stops.Wait);
                middleAge=Age(middleAge,want<=stops.Middle,dt,stops.Wait);
                if(want>Step || stops.Wait==0)Step=want;
                else
                {
                    if(Step>stops.Middle)Tighten(stops.Middle,middleAge,stops.Wait,ref dt);
                    if(Step>stops.Near)Tighten(stops.Near,nearAge,stops.Wait,ref dt);
                }
                Zoom.Advance(Step,dt);
            }
            internal float Remaining(ZoomStops stops)
            {
                double age=Step>stops.Middle?middleAge:nearAge;
                return age<0?0:(float)Math.Max(0,stops.Wait-age);
            }
            private static double Age(double t,bool clear,float dt,float wait)
            {
                return !clear ? -1 : t<0 ? 0 : Math.Min(wait+dt,t+dt);
            }
            private void Tighten(float next,double age,float wait,ref float remaining)
            {
                if(age<wait-1e-6)return;
                float after=(float)Math.Max(0,Math.Min(remaining,age-wait));
                Zoom.Advance(Step,remaining-after);
                Step=next;
                remaining=after;
            }
        }
        private Band compact, regional;
        internal float Radar {get{return compact.Zoom.Value;}}
        internal float Region {get{return regional.Zoom.Value;}}
        internal float RadarStep {get{return compact.Step;}}
        internal float RegionStep {get{return regional.Step;}}
        private ScopePlan plan;
        internal float Remaining(bool map)
        {
            return map?regional.Remaining(plan.Region):compact.Remaining(plan.Radar);
        }
        internal void Reset(ScopePlan value=null)
        {
            plan=value??ScopePlan.Defaults;
            compact.Reset(plan.Radar.Far);
            regional.Reset(plan.Region.Middle);
        }
        internal void Advance(ScopeDemand focus,float dt)
        {
            if(plan==null)Reset(focus.Plan);
            if(!(dt>0) || float.IsInfinity(dt))return;
            if(plan!=focus.Plan)
            {
                // Editing a timer or the symbol style must not send an
                // already settled display back to its start-up extent.
                if(!plan.Radar.SameRanges(focus.Plan.Radar))compact.Reset(focus.Plan.Radar.Far);
                if(!plan.Region.SameRanges(focus.Plan.Region))regional.Reset(focus.Plan.Region.Middle);
                plan=focus.Plan;
            }
            compact.Advance(focus.Radar,plan.Radar,dt);
            regional.Advance(focus.Region,plan.Region,dt);
        }
    }

    internal struct ScopeScale
    {
        private float meters;
        private bool metric;
        internal string Label;
        internal float Width;
        internal float Meters {get{return meters;}}
        internal void Set(float pixelsPerMeter,float panelWidth,bool useMetric)
        {
            // Choose a round value but size the line with this frame's exact
            // terrain/contact projection, even halfway through a transition.
            float unit=useMetric?1000:1852;
            double limit=panelWidth*.28/(pixelsPerMeter*unit);
            if(!(limit>0) || double.IsInfinity(limit)){this=default(ScopeScale);return;}
            // Power-of-two labels stay legible through continuous changes.
            double value=Math.Pow(2,Math.Floor(Math.Log(limit,2)));
            float span=(float)(unit*value);
            if(meters!=span || metric!=useMetric || Label==null)
            {
                meters=span;
                metric=useMetric;
                Label=value.ToString("0.####",CultureInfo.InvariantCulture)+(metric?" KM":" NM");
            }
            Width=meters*pixelsPerMeter;
        }
    }
}
