using System;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private string speed, altitude, clock, score;
        private int speedDigit=int.MinValue,altitudeDigit=int.MinValue,lastTime=-1;
        private float tapeSpeed,tapeAltitude;
        private void ReadFlightInstruments(Aircraft plane,bool showClock)
        {
            bool metric=PlayerSettings.unitSystem==PlayerSettings.UnitSystem.Metric;
            tapeSpeed=FlightviewPlugin.Instance.DisplaySpeed(plane)*(metric ? 3.6f : 1.943844f);
            tapeAltitude=plane.transform.position.GlobalY()*(metric ? 1f : 3.28084f);
            int speedNow=Mathf.FloorToInt(tapeSpeed),altitudeNow=(int)tapeAltitude;
            if(speedNow!=speedDigit){speedDigit=speedNow;speed=speedDigit.ToString();}
            if(altitudeNow!=altitudeDigit){altitudeDigit=altitudeNow;altitude=altitudeDigit.ToString();}
            bool physical=PhysicalLayer.Active(plane);
            var aoa=physical ? PhysicalInstruments.Alpha : default(PhysicalInstruments.AirValue);
            var mach=physical ? PhysicalInstruments.Mach : default(PhysicalInstruments.AirValue);
            UpdateAirData(aoa.Text,aoa.Ink,mach.Text,mach.Ink);
            if(!showClock)return;
            // Match the mission clock.
            int now=MissionManager.i ? Mathf.Max(0,(int)(MissionManager.i.MissionTime*100f)) : 0;
            if(now==lastTime)return;
            lastTime=now;
            clock=string.Format("{0:00}:{1:00}:{2:00}",now/6000,now/100%60,now%100);
        }

        // Mirror one scale around the HUD center.
        private void DrawLevelGauge(float x, Rect panel, bool left, float fraction, Color color, string label)
        {
            DrawGaugeRail(x,panel,left,0f,fraction,color);
            float direction=left?1f:-1f;
            const float points = 15f;
            Text(x+direction*9f-Mathf.Min(132,Measure(label,points))*.5f,panel.yMax+5f,label,points,color,132);
        }

        private bool DrawPropulsion(Aircraft plane)
        {
            float forward,reverse;
            if(PhysicalLayer.Active(plane))
            {
                PhysicalInstruments.NozzlePose pose;
                bool nozzle=PhysicalInstruments.Nozzle(out pose);
                NativeFlightIndicators.ShowOverlayCaption(nozzle && !string.IsNullOrEmpty(pose.Caption) ? plane : null);
                if(nozzle)
                {
                    Vector2 pivot=new Vector2(1408,434);
                    var color=Tint(InstrumentInk,pose.Alpha);
                    var matrix=GUI.matrix;
                    try
                    {
                        Center("nozzleFrame",pivot,86,86,color);
                        GUIUtility.RotateAroundPivot(pose.Demand,pivot);
                        Center("nozzleCommand",pivot,86,86,Tint(color,.74f));
                        GUI.matrix=matrix;
                        GUIUtility.RotateAroundPivot(pose.Angle,pivot);
                        Center("nozzleNeedle",pivot,86,86,color);
                    }
                    finally { GUI.matrix=matrix; }
                    if(!string.IsNullOrEmpty(pose.Caption))
                        Text(pivot.x-Mathf.Min(116,Measure(pose.Caption,15))*.5f,482,pose.Caption,15,color,116);
                    return true;
                }
                if(!PhysicalInstruments.Fan(plane,out forward,out reverse))return false;
            }
            else
            {
                string caption; Vector2 label; float opacity;
                if(StoreDisplay.NozzleCaption(out caption,out label,out opacity))
                {
                    Text(label.x,label.y-2,caption,15,Tint(InstrumentInk,opacity));
                    return true;
                }
                if(!StoreDisplay.FanReading(out forward,out reverse))return false;
            }
            DrawFanGauge(forward,reverse);
            return true;
        }

        private void DrawFanGauge(float forward,float reverse)
        {
            const float x = 1400f, center = 430f, halfHeight = 50f;
            var rail = new Rect(x, center - halfHeight, 16f, 2f * halfHeight);
            DrawGaugeRail(x, rail, true, .5f, .5f + .5f * (forward - reverse), InstrumentInk);
            string label = forward > .001f ? "FAN FWD" : reverse > .001f ? "FAN REV" : "FAN IDLE";
            Text(x + 8f - Mathf.Min(116,Measure(label, 15f)) / 2f, rail.yMax + 5f, label, 15f, InstrumentInk,116);
        }

        private void DrawGaugeRail(float x, Rect panel, bool left, float origin, float value, Color color)
        {
            InstrumentArtwork.Gauge(x, panel, left, origin, value, color);
        }

        private void ReadoutFrame(string key)
        {
            Rect slot = data.Widgets[key].Rect;
            InstrumentArtwork.Readout(slot,key=="altitudeFrame", InstrumentInk);
        }

        private void StrokeRect(Rect box, float width, Color color)
        {
            Sprite("solid", new Rect(box.xMin, box.yMin, box.width, width), color);
            Sprite("solid", new Rect(box.xMin, box.yMax - width, box.width, width), color);
            Sprite("solid", new Rect(box.xMin, box.yMin + width, width, box.height - 2f * width), color);
            Sprite("solid", new Rect(box.xMax - width, box.yMin + width, width, box.height - 2f * width), color);
        }

        private void DrawCompass(float heading)
        {
            int degree=HudMotion.Heading(heading);
            var compass=data.Widgets["headingTape"].Rect;
            float center=compass.center.x, tapeY=compass.center.y+4f;
            const float halfWidth=HudMotion.TapeHalfWidth;
            const float step=HudMotion.HeadingStep, spacing=HudMotion.TickSpacing;
            // Keep a small font-bearing clearance above the ticks. The atlas
            // cap height and its drop shadow otherwise touch the center mark.
            float textY=Mathf.Min(data.Widgets["headingText"].Rect.y+10f-CapHeight(18)*.5f,
                tapeY-CapHeight(18)-3f);
            int first=Mathf.CeilToInt(heading/step-halfWidth/spacing);
            int last=Mathf.FloorToInt(heading/step+halfWidth/spacing);
            for(int tick=first;tick<=last;tick++){
                float offset=(tick-heading/step)*spacing;
                if(Mathf.Abs(offset)>=halfWidth)continue;
                float x=center+offset;
                bool named=tick%4==0, medium=tick%2==0;
                    InstrumentArtwork.CompassTick(x,tapeY,named,medium,InstrumentInk);
                if(named && HudMotion.ShowBearing(offset) && Mathf.Abs(offset)>(Measure("NE",18)+Measure("000",18))*.5f+5f){
                    string name=Bearings[((tick/4)%8+8)%8];
                    Text(x-Measure(name,18)*.5f,textY,name,18,InstrumentInk);
                }
            }
            string bearing=degree.ToString("000");
            Text(center-Measure(bearing,18)*.5f,textY,bearing,18,InstrumentInk);
        }

        private static readonly string[] Bearings = {"N","NE","E","SE","S","SW","W","NW"};

        private void Tape(string panel,float value,bool right)
        {
            var box=data.Widgets[panel].Rect;
            var tape=new HudMotion.Tape();
            tape.Set(value,!right);
            var saved=GUI.color;
            GUI.color=Tint(InstrumentInk,.5f);
            for(int i=-10;i<=10;i++){
                int mark=tape.Base+i*tape.Minor;
                float y=box.center.y+tape.Offset-i*HudMotion.Tape.Pitch;
                float y0=Mathf.Max(y-1f,box.yMin),y1=Mathf.Min(y+1f,box.yMax);
                if(y0>=y1)continue;
                float width=mark%tape.Major==0 ? 15f : 10f;
                float x=right ? box.center.x : box.center.x-width;
                // Flat 2px tile with straight ends, clipped at the window.
                GUI.DrawTexture(new Rect(x,y0,width,y1-y0),Texture2D.whiteTexture);
            }
            GUI.color=saved;
        }

        private void Stat(float x, float y, string name, string value)
        {
            Text(x, y, name, 22, InstrumentInk);
            Text(x + Measure(name, 22) + 10, y, value, 22, InstrumentInk);
        }
    }
}
