// Flightview's Auto / inset subset of this project's TracerCam 0.4.0.
using UnityEngine;

namespace Flightview
{
    internal sealed partial class TracerFeed
    {
        readonly RaycastHit[] hits=new RaycastHit[16];

        // Keep the camera on the near side of terrain, even in a low pass.
        Vector3 Clear(Vector3 center,Vector3 eye)
        {
            var delta=eye-center;
            float distance=delta.magnitude;
            if(distance<.01f)return eye;
            var dir=delta/distance;
            int count=Physics.RaycastNonAlloc(center,dir,hits,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++){
                var hit=hits[i];
                if(missile && hit.transform.IsChildOf(missile.transform))continue;
                if(hit.distance>.5f)distance=Mathf.Min(distance,Mathf.Max(.4f,hit.distance-.45f));
            }
            return center+dir*distance;
        }
        void Place(CameraStateManager mgr, Vector3 center,float elapsed)
        {
            // Keep the horizon stable during vertical dives, without inheriting missile roll.
            Vector3 axis=Vector3.Cross(Vector3.up,forward);
            if(axis.sqrMagnitude<.01f)axis=right==Vector3.zero?host.transform.right:right;
            if(Vector3.Dot(axis,right)<0)axis=-axis;
            right=Vector3.ProjectOnPlane(axis,forward).normalized;
            if(right.sqrMagnitude<.1f)right=Vector3.Cross(Vector3.forward,forward).normalized;
            Vector3 up=Vector3.Cross(forward,right).normalized;
            Vector3 eye,look;
            float fov;
            if(phase==Phase.Impact){
                float u=Mathf.SmoothStep(0,1,elapsed/ImpactHold);
                float size=round!=null?1:1.55f;
                Vector3 back=Vector3.ProjectOnPlane(forward,Vector3.up).normalized;
                if(back.sqrMagnitude<.01f)back=Vector3.Cross(right,Vector3.up).normalized;
                eye=center+size*(right*(23-8*u)-back*34+Vector3.up*(11+5*u));
                look=center+Vector3.up*(size*3);
                eye=Clear(center+Vector3.up*1.7f,eye);
                fov=43-4*u;
            }else{
                bool gun=phase==Phase.Gun;
                float scale=gun?2.2f:1;
                const float aft=12f,side=3f,height=2.4f;
                eye=center+scale*(-forward*aft+right*side+up*height);
                eye.y=Mathf.Max(eye.y,center.y+scale);
                look=center+forward*(gun?13:2);
                eye=Clear(center,eye);
                fov=38;
            }
            if((eye-look).sqrMagnitude<.01f)return;
            var dir=(look-eye).normalized;
            var vertical=Mathf.Abs(dir.y)>.975f?Vector3.Cross(dir,right):Vector3.up;
            var c=mgr.mainCamera;
            var rotation=Quaternion.LookRotation(dir,vertical);
            ShowInset(c,eye,rotation,fov);
            shown=true;
        }
    }
}
