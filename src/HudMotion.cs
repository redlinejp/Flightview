using System;

namespace Flightview
{
    // Screen-space instrument geometry and continuous-time display filtering.
    // No seeker, guidance or inventory decisions are made here.
    internal static class HudMotion
    {
        internal const float HeadingStep=45f/4, TickSpacing=30f, TapeHalfWidth=134f;
        internal const float WeaponInterval=.46f;
        // The warning lamp has one phase for every instrument. Keep its
        // cadence in seconds and start with a full lit interval on acquisition.
        internal struct WarningLamp
        {
            private string active;
            private double elapsed;
            internal bool Advance(string title,float delta)
            {
                if(active!=title){active=title;elapsed=0;}
                else elapsed+=Math.Max(0,delta);
                if(string.IsNullOrEmpty(title))return false;
                bool missile=title=="MISSILE ALERT";
                double period=missile?1.20:.40;
                return (elapsed+.000001)%period<(missile?.63:.20);
            }
        }
        internal static bool ShowBearing(float offset)
        {
            return Math.Abs(offset)>40 && Math.Abs(offset)<TapeHalfWidth;
        }
        internal static int Heading(float degrees)
        {
            int rounded=(int)Math.Round(degrees,MidpointRounding.AwayFromZero)%360;
            return rounded<0 ? rounded+360 : rounded;
        }

        // Offset both tapes smoothly across a zero crossing, including below sea level.
        internal struct Tape
        {
            internal int Minor, Major, Base;
            internal float Offset;
            internal const float Pitch=8f;
            internal void Set(float reading, bool speed)
            {
                Minor=speed ? 2 : 20;
                Major=5*Minor;
                int index=(int)Math.Floor(reading/Minor);
                Base=index*Minor;
                Offset=(reading/Minor-index)*Pitch;
            }
        }

        internal struct Message
        {
            private string current;
            private double age;
            internal bool Advance(string message, float interval, float dt)
            {
                if(current!=message) { current=message; age=0; }
                else age+=Math.Max(0,dt);
                return !string.IsNullOrEmpty(current) && (interval<=0 || age%(2*interval)<interval*1.3);
            }
        }

        internal static float Need(float right,float forward)
        {
            return Math.Max(Math.Abs(right),forward>=0 ? forward*.75f : -forward*1.5f);
        }

        internal struct Zoom
        {
            internal float Value;
            internal float Advance(float desired,float dt)
            {
                if(dt<=0)return Value;
                Value+=(desired-Value)*(float)(1.0-Math.Exp(-7.0*dt));
                if(Math.Abs(Value-desired)<.25f)Value=desired;
                return Value;
            }
        }
    }
}
