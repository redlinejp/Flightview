using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    // A fixed attitude instrument. Free look, camera zoom and resolution never
    // change the pitch readout. Drawing and collision reservations share one pass.
    internal static class PitchLadder
    {
        private static readonly string[] Labels=MakeLabels();
        private static string[] MakeLabels()
        {
            var labels=new string[37];
            for(int i=0;i<labels.Length;i++) labels[i]=((i-18)*5).ToString();
            return labels;
        }

        private static bool Axis(float a,float d,float lo,float hi,ref float first,ref float last)
        {
            if(Mathf.Abs(d)<.00001f)return a>=lo && a<=hi;
            float x=(lo-a)/d,y=(hi-a)/d;
            first=Mathf.Max(first,Mathf.Min(x,y));
            last=Mathf.Min(last,Mathf.Max(x,y));
            return last>=first;
        }

        // Trim the stroke at each text boundary without moving the horizon or snapping
        // a whole rung away. There are at most six short center-message rectangles.
        private static void Stroke(Vector2 a,Vector2 b,float weight,Color ink,List<Rect> avoid,int start=0)
        {
            var d=b-a;
            if(avoid!=null)
            {
                for(int i=start;i<avoid.Count;i++)
                {
                    var r=avoid[i];
                    float first=0,last=1;
                    if(!Axis(a.x,d.x,r.xMin,r.xMax,ref first,ref last) ||
                       !Axis(a.y,d.y,r.yMin,r.yMax,ref first,ref last))continue;
                    if(first*d.magnitude>=3f)Stroke(a,a+d*first,weight,ink,avoid,i+1);
                    if((1-last)*d.magnitude>=3f)Stroke(a+d*last,b,weight,ink,avoid,i+1);
                    return;
                }
            }
            InstrumentArtwork.Line(a,b,weight,ink);
        }

        private static bool Blocked(Rect box,List<Rect> avoid)
        {
            if(avoid!=null)foreach(var r in avoid)if(r.Overlaps(box))return true;
            return false;
        }

        internal static void Draw(Transform attitude,float scale,Rect panel,Color ink,
            Func<string,float,float> measure,Action<float,float,string,float,Color> text,
            List<Rect> spaces=null,List<Rect> avoid=null,float digitHeight=12.6f)
        {
            if(!attitude || scale<=0f) return;
            const float step=2.5f, spacing=60f, caption=14f;
            var forward=attitude.forward;
            float pitch=Mathf.Atan2(forward.y,Mathf.Sqrt(forward.x*forward.x+forward.z*forward.z))*Mathf.Rad2Deg;
            Vector2 across=new Vector2(attitude.up.y,attitude.right.y).normalized;
            if(across==Vector2.zero) across=new Vector2(1,0);
            var down=new Vector2(-across.y,across.x);
            int nearest=Mathf.RoundToInt(pitch/step);
            float weight=Mathf.Max(1.7f,1.18f/scale);
            for(int mark=nearest-3;mark<=nearest+3;mark++)
            {
                float offset=(pitch/step-mark)*spacing;
                if(Mathf.Abs(offset)>=150 || Mathf.Abs(mark)>36) continue;
                bool major=(mark&1)==0, horizon=mark==0;
                float inner=59f, outer=horizon?150f:major?115f:107f;
                Vector2 middle=panel.center+down*offset;
                float clearance=Mathf.Min(middle.y-panel.yMin,panel.yMax-middle.y)-Mathf.Abs(across.y)*outer-6f;
                float fade=Mathf.Min(150f-Mathf.Abs(offset),clearance);
                if(fade<=0)continue;
                var color=ink;
                color.a*=Mathf.SmoothStep(0,1,fade/18f)*(major?1f:.81f);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Vector2 axis=across*sign;
                    Vector2 tip=middle+axis*outer;
                    if(spaces!=null)
                    {
                        // Short boxes keep a banked rung from blocking an entire caption quadrant.
                        int steps=Mathf.Abs(across.y)>.18f?3:1;
                        for(int i=0;i<steps;i++)
                        {
                            Vector2 a=middle+axis*Mathf.Lerp(inner,outer,i/(float)steps);
                            Vector2 b=middle+axis*Mathf.Lerp(inner,outer,(i+1)/(float)steps);
                            spaces.Add(Rect.MinMaxRect(Mathf.Min(a.x,b.x)-4,Mathf.Min(a.y,b.y)-6,
                                Mathf.Max(a.x,b.x)+4,Mathf.Max(a.y,b.y)+6));
                        }
                    }
                    else
                    {
                        int n=mark<0?(major?4:3):1;
                        float length=(outer-inner-(n-1)*6f)/n;
                        for(int i=0;i<n;i++)
                        {
                            Vector2 start=middle+axis*(inner+i*(length+6f));
                            Stroke(start,start+axis*length,horizon?weight*1.3f:weight,color,avoid);
                        }
                        if(!horizon) Stroke(tip,tip+down*(mark<0?-5:5),weight,color,avoid);
                    }
                    if(!major || horizon) continue;
                    var label=Labels[mark/2+18];
                    float w=measure(label,caption);
                    // Move wider native numerals out from the tips, never into a dash.
                    float shift=Mathf.Max(138f,outer+6f+Mathf.Abs(axis.x)*w*.5f+Mathf.Abs(axis.y)*digitHeight*.5f);
                    var pos=middle+axis*shift;
                    var box=new Rect(pos.x-w*.5f,pos.y-digitHeight*.5f,w,digitHeight);
                    if(box.yMin<panel.yMin+4 || box.yMax>panel.yMax-4 || box.xMin<panel.xMin+22f ||
                       box.xMax>panel.xMax-22f || Blocked(box,avoid)) continue;
                    if(spaces!=null) spaces.Add(box);
                    else text(box.x,box.y,label,caption,color);
                }
            }
        }
    }
}
