using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace Flightview
{
    // Track confirmed contacts even after their animations expire. Dropping a
    // lock retires its entry so that a fresh acquisition gets exactly one cue.
    internal sealed class LockFeedback
    {
        internal const float Duration=.4f;
        private readonly Dictionary<Unit,float> since=new Dictionary<Unit,float>();
        private readonly List<Unit> expired=new List<Unit>();
        private Aircraft owner;

        internal void Sync(Aircraft aircraft,HashSet<Unit> confirmed,float now)
        {
            if(owner!=aircraft){since.Clear();owner=aircraft;}
            foreach(var pair in since)if(!confirmed.Contains(pair.Key))expired.Add(pair.Key);
            foreach(var unit in expired)since.Remove(unit);
            expired.Clear();
            foreach(var unit in confirmed)if(!since.ContainsKey(unit))since.Add(unit,now);
        }

        internal bool Active(Unit unit,float now,out float progress)
        {
            float start;
            progress=0;
            if(!since.TryGetValue(unit,out start))return false;
            progress=(now-start)/Duration;
            return progress>=0 && progress<1;
        }

        internal static float Ease(float t){return 1-(1-t)*(1-t)*(1-t);}
    }

    internal sealed partial class FlightHudOverlay
    {
        private readonly LockFeedback feedback=new LockFeedback();

        internal void DrawLockFeedback(Aircraft plane)
        {
            // Draw() has already refreshed the same contact set used by the
            // target list. Never ask the game to highlight or select a unit.
            float now=Time.unscaledTime;
            feedback.Sync(plane,confirmed,now);
            var style=DisplayPlan.Effect;
            if(style==LockEffect.Off)return;
            foreach(var unit in confirmed){
                float t,size;
                Vector2 center;
                Color tint;
                if(!feedback.Active(unit,now,out t) || !unit || unit.disabled || Incoming(unit) ||
                   DynamicMap.GetFactionMode(unit.NetworkHQ)!=FactionMode.Enemy ||
                   !FindMarker(unit,out center,out size,out tint))continue;

                if(DisplayPlan.AlternateEnemyColors)tint=Tint(HudTheme.Alert,tint.a);
                DrawWave(center,size*.5f,tint,style,t);
            }
        }

        private static bool FindMarker(Unit unit,out Vector2 point,out float size,out Color ink)
        {
            point=Vector2.zero;size=0;ink=Color.clear;
            if(PhysicalLayer.PhysicalMode){
                var manager=PhysicalHUDMarkerManager.i;
                PhysicalHUDMarkerManager.MarkerData marker;
                if(!manager || !manager.TryGetMarker(unit,out marker))return false;
                point=marker.screenPos;
                size=marker.pixelSize.x;
                ink=((Color)marker.color).gamma;
            }else{
                var markers=EnemyColors.CanvasMarkers;
                if(markers==null)return false;
                foreach(var marker in markers){
                    if(marker==null || marker.unit!=unit || !marker.image || !marker.image.isActiveAndEnabled)continue;
                    var rect=marker.image.rectTransform;
                    point=rect.TransformPoint(rect.rect.center);
                    size=rect.rect.width*Mathf.Abs(rect.lossyScale.x);
                    ink=marker.image.color;
                    break;
                }
            }
            point.y=Screen.height-point.y;
            return size>0 && ink.a>0 && point.x>=0 && point.x<=Screen.width && point.y>=0 && point.y<=Screen.height;
        }
    }
}
