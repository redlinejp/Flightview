// Flightview's Auto / inset subset of this project's TracerCam 0.4.0.
using UnityEngine;

namespace Flightview
{
    internal sealed partial class TracerFeed
    {
        readonly PodWindow pod=new PodWindow();
        RenderTexture podPicture;
        int lastPod=-1;
        float returnAt, burstStart, lastRoundTime=float.NegativeInfinity;
        bool waitForRelease, burstVisible;

        void ResetPreview()
        {
            returnAt=0;
            lastRoundTime=float.NegativeInfinity;
            waitForRelease=burstVisible=false;
        }

        // Measure the gap in simulation time so slow motion doesn't turn a
        // single burst into a series of cuts. Only the first tracer renews it.
        bool AcceptRound()
        {
            if(Time.time-lastRoundTime>.3f){
                burstStart=Time.unscaledTime;
                waitForRelease=burstVisible=false;
            }
            lastRoundTime=Time.time;
            return !waitForRelease;
        }

        void CheckPreview()
        {
            // Renew only when we pick up the new burst, never for each trailing
            // round or for a missile returning from the background.
            if(phase==Phase.Gun && lit && !burstVisible && started>=burstStart){
                burstVisible=true;
                returnAt=0;
            }
            if(returnAt==0 || Time.unscaledTime<returnAt)return;

            // Start the timer only when the next shot actually renders.
            if(pendingLaunch && flights.Count>0){
                FollowMissile(flights[flights.Count-1]);
                return;
            }
            var nextTracer=lead.Live?lead:tail;
            if(!burstVisible && nextTracer.Live && nextTracer.time>=burstStart){
                if(nextTracer.bullet==tail.bullet)tail=default(Tracer);
                lead=default(Tracer);
                FollowRound(nextTracer.bullet,nextTracer.time);
                burstVisible=true;
                returnAt=0;
                return;
            }
            waitForRelease=burstVisible;
            Finish();
        }

        void PresentPod(RenderTexture image)
        {
            podPicture=image;
            lastPod=Time.frameCount;
        }
        void ShowPod(CameraStateManager cam)
        {
            HideInset();
            pod.Prepare(host,cam,2f,false,true,false,false);
            if(pod.Watching)LayoutInset(cam.mainCamera);
        }
    }
}
