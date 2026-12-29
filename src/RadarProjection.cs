using UnityEngine;

namespace Flightview
{
    // All symbols (including terrain, when zoomed) share the instrument's
    // unrotated design coordinates. The layout transform is applied once.
    internal struct RadarProjection
    {
        internal Vector3 Forward, Right;
        internal float Heading;

        internal static float? Course(float east,float north,float minSquared)
        {
            float square=east*east+north*north;
            if(!(square>minSquared) || float.IsInfinity(square))return null;
            return Mathf.Atan2(east,north)*Mathf.Rad2Deg;
        }

        internal static RadarProjection From(Transform pose)
        {
            Vector3 forward = Vector3.ProjectOnPlane(pose.forward, Vector3.up);
            float heading;
            if (forward.sqrMagnitude > .000001f)
            {
                forward = forward.normalized;
                heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            }
            else
            {
                // At vertical pitch there is no projected nose. Keep a
                // well-defined heading instead of collapsing onto ownship.
                heading = pose.eulerAngles.y;
                forward = new Vector3(Mathf.Sin(heading*Mathf.Deg2Rad),0,Mathf.Cos(heading*Mathf.Deg2Rad));
            }
            return new RadarProjection { Forward=forward, Right=Vector3.Cross(Vector3.up,forward), Heading=heading };
        }

        internal Vector2 Relative(Vector3 delta)
        {
            return new Vector2(Vector3.Dot(delta,Right), -Vector3.Dot(delta,Forward));
        }

        // Never move a distant track onto the rim. Fit only the part of the
        // symbol that could cross the frame, keeping its center at the fix.
        internal static float Fit(Rect frame, Vector2 point, float halfSpan)
        {
            if (!frame.Contains(point)) return 0f;
            float space = Mathf.Min(Mathf.Min(point.x-frame.xMin,frame.xMax-point.x),
                                    Mathf.Min(point.y-frame.yMin,frame.yMax-point.y))-1.5f;
            if (!(space >= 1f) || !(halfSpan > 0f)) return 0f;
            return Mathf.Min(1f,space / halfSpan);
        }

        internal static float RotatedRadius(float side, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return side * .5f * (Mathf.Abs(Mathf.Cos(a)) + Mathf.Abs(Mathf.Sin(a)));
        }
    }
}
