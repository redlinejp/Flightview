using UnityEngine;

namespace Flightview
{
    // The stock condition already includes this part's individual red threshold.
    // Keep a faint healthy panel, let damage flash at full native intensity,
    // then retain the last damaged region while the reference display fades.
    internal static class DamageView
    {
        internal struct Pose
        {
            internal Vector2 Center,Size;
            internal float Angle,Flip;
        }

        // The bottom left, top left and bottom right points are in the native
        // background's local coordinates. They include any nested mirroring.
        internal static bool Project(Rect frame, Vector2 size, Vector2 a, Vector2 b, Vector2 d, out Pose pose)
        {
            pose=default(Pose);
            if(frame.width<=0 || frame.height<=0 || size.x<=0 || size.y<=0)return false;
            Vector2 right=d-a,up=b-a;
            float determinant=right.x*up.y-right.y*up.x;
            if(Mathf.Abs(determinant)<.000001f)return false;
            float ratio=Mathf.Min(size.x/frame.width,size.y/frame.height);
            pose.Center=((b+d)*.5f-frame.center)*ratio;
            pose.Size=new Vector2(right.magnitude,up.magnitude)*ratio;
            pose.Angle=Mathf.Atan2(right.y,right.x)*Mathf.Rad2Deg;
            pose.Flip=determinant<0 ? -1 : 1;
            return true;
        }

        internal static Color Section(float condition, bool detached, Color source, Color normal, Color alert)
        {
            if(detached){
                // Preserve the native detached-part swatch, including when its fade reaches zero.
                if(source.r<.01f || source.g>.01f || source.b<.01f)source=alert;
                source.a=Mathf.Max(source.a,.94f);
                return source;
            }
            float loss=1f-Mathf.Clamp01(condition);
            if(loss<=.001f)return new Color(normal.r*.56f,normal.g*.56f,normal.b*.56f,.16f);
            if(source.r+source.g+source.b<.01f)source=alert;
            source.a=Mathf.Max(source.a,.24f+.61f*loss);
            return source;
        }
    }
}
