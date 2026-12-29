using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace Flightview
{
    // The physical HUD sits on a plane normal to the airframe. Looking toward
    // a distant point on that plane can put one side of the native CCIP quad
    // beyond the HUD camera's far clip even in the middle of the viewport.
    internal static class ImpactDepth
    {
        private static readonly FieldInfo Pipper=AccessTools.Field(typeof(PhysicalHUDBombingState),"ccipPipper");
        private static readonly FieldInfo Line=AccessTools.Field(typeof(PhysicalHUDBombingState),"ccipFallLine");
        private static PhysicalHUDBombingState station;
        private static MeshRenderer impact,fall;
        private static Geometry ring,trajectory;

        private struct Geometry
        {
            private Transform node,parent;
            private Vector3 position,scale;
            internal void Place(Transform item,Vector3 eye,float factor)
            {
                node=item;parent=item.parent;
                position=node.localPosition;
                scale=node.localScale;
                // Homothety about the eye preserves every projected vertex,
                // including the fall-line junction and time-of-flight label.
                node.position=eye+(node.position-eye)*factor;
                node.localScale=scale*factor;
            }
            internal void Restore()
            {
                if(node && node.parent==parent){
                    node.localPosition=position;
                    node.localScale=scale;
                }
                node=parent=null;
            }
        }
        internal static void Restore(){ring.Restore();trajectory.Restore();}
        internal static void Clear(){Restore();station=null;impact=fall=null;}

        internal static void Present(PhysicalHUDWeaponState active,Camera overlay)
        {
            Restore();
            var state=active as PhysicalHUDBombingState;
            if(!state || !overlay || overlay.orthographic){station=null;impact=fall=null;return;}
            if(station!=state || !impact){
                station=state;
                impact=Pipper.GetValue(state) as MeshRenderer;
                fall=Line.GetValue(state) as MeshRenderer;
            }
            if(!impact || !impact.enabled || !impact.gameObject.activeInHierarchy || impact.forceRenderingOff)return;
            var eye=overlay.transform.position;
            var axis=overlay.transform.forward;
            var node=impact.transform;
            var bounds=impact.localBounds;
            float depth=Vector3.Dot(node.TransformPoint(bounds.center)-eye,axis);
            float far=overlay.farClipPlane;
            if(!(far>1 && depth>overlay.nearClipPlane && depth<far*4f))return;
            var extents=bounds.extents;
            float half=Math.Abs(Vector3.Dot(node.TransformVector(Vector3.right),axis))*extents.x+
                       Math.Abs(Vector3.Dot(node.TransformVector(Vector3.up),axis))*extents.y+
                       Math.Abs(Vector3.Dot(node.TransformVector(Vector3.forward),axis))*extents.z;
            float limit=far-.1f;
            if(!(depth+half>limit))return;
            float factor=limit/(depth+half);
            if(!(factor>0 && factor<1 && (depth-half)*factor>overlay.nearClipPlane))return;
            ring.Place(node,eye,factor);
            if(fall && fall.enabled && fall.gameObject.activeInHierarchy && !fall.forceRenderingOff && fall.transform.parent==node.parent)
                trajectory.Place(fall.transform,eye,factor);
        }
    }
}
