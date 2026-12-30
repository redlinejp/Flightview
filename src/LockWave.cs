using UnityEngine;

namespace Flightview
{
    // The sample and the live display share all the animation geometry.
    internal sealed partial class FlightHudOverlay
    {
        private static void DrawWave(Vector2 center,float radius,Color tint,LockEffect style,float t)
        {
            if(style==LockEffect.Off || t<0 || t>=1)return;
            float stroke=Mathf.Max(1.4f,radius*.125f);
            // Screen Y increases downwards here. Only the outside wave
            // turns. The stock symbol underneath is never moved or scaled.
            float ease=LockFeedback.Ease(t);
            float theta=style==LockEffect.ShockwaveSpin?ease*Mathf.PI*.5f:0;
            if(t<.29f){
                float flash=1-t/.29f;
                var bright=Color.Lerp(tint,Color.white,.76f*flash);
                bright.a=tint.a*flash;
                Diamond(center,radius,0,stroke*1.45f,bright);
            }
            Diamond(center,radius*(1+1.8f*ease),theta,stroke,Tint(tint,1-t));
        }

        internal static void DrawLockSample(Rect area,bool alternate,LockEffect style,float elapsed)
        {
            if(area.width<=0 || area.height<=0)return;
            var theme=HudTheme.Colors;
            var idle=alternate?HudTheme.Ink:theme?theme.HudUnitHostile:Color.red;
            var picked=alternate?EnemyColors.Amber:theme?theme.HudUnitSelected:HudTheme.Ink;
            var locked=alternate?HudTheme.Alert:picked;
            var center=area.center;
            float radius=area.width*.048f;
            float stroke=Mathf.Max(1.5f,radius*.086f);
            var dx=new Vector2(area.width/3f,0);
            int before=GUI.depth;
            var tint=GUI.color;
            try{
                GUI.depth=-55;
                GUI.color=Color.white;
                Diamond(center-dx,radius,0,stroke,idle);
                Diamond(center,radius,0,stroke,picked);
                Diamond(center+dx,radius,0,stroke,locked);
                DrawWave(center+dx,radius,locked,style,elapsed/LockFeedback.Duration);
            }finally{GUI.depth=before;GUI.color=tint;}
        }

        private static void Diamond(Vector2 center,float radius,float theta,float width,Color ink)
        {
            var x=new Vector2(Mathf.Cos(theta),Mathf.Sin(theta))*radius;
            var y=new Vector2(-x.y,x.x);
            InstrumentArtwork.Line(center+x,center+y,width,ink);
            InstrumentArtwork.Line(center+y,center-x,width,ink);
            InstrumentArtwork.Line(center-x,center-y,width,ink);
            InstrumentArtwork.Line(center-y,center+x,width,ink);
        }
    }
}
