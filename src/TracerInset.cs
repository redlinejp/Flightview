// Flightview's Auto / inset subset of this project's TracerCam 0.4.0.
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering;
using NuclearOption.Effects.VolumetricClouds;
using HarmonyLib;
using System.Collections.Generic;

namespace Flightview
{
    internal sealed partial class TracerFeed
    {
        Camera feed;
        RenderTexture picture;
        Rect frame;
        int lastFeed=-1;
        bool subscribed;
        RenderTexture CurrentImage {get{return lastPod==Time.frameCount?podPicture:lastFeed==Time.frameCount && shown?picture:null;}}
        internal bool HasFrame {
            get{var image=CurrentImage;return (image && image.IsCreated() && host && Ready) || ExternalFrame;}
        }

        UniversalAdditionalCameraData feedData;
        ScriptableRenderPass particles;

        // Smoke, exhaust and bright tracers use a separate draw pass. Keep cloud
        // simulation and its full-resolution history on the flight camera alone.
        static ScriptableRenderPass ParticlePass(ScriptableRenderer renderer)
        {
            var list=AccessTools.Field(typeof(ScriptableRenderer),"m_RendererFeatures");
            var effects=list==null?null:list.GetValue(renderer) as List<ScriptableRendererFeature>;
            if(effects!=null)foreach(var effect in effects){
                if(!(effect is VolumetricCloudFeature) || !effect.isActive)continue;
                var field=AccessTools.Field(typeof(VolumetricCloudFeature),"preCloudObjectsPass");
                if(field!=null)return field.GetValue(effect) as ScriptableRenderPass;
            }
            return null;
        }
        void BeginInset(ScriptableRenderContext context,Camera camera)
        {
            if(camera==feed && particles!=null && feedData){
                try{feedData.scriptableRenderer.EnqueuePass(particles);}
                catch(System.Exception e){particles=null;plugin.Notice("TracerCam secondary effects disabled. "+e.Message);}
            }
        }

        void HideInset()
        {
            if(feed && feed.enabled)feed.enabled=false;
            lastFeed=lastPod=-1;
            podPicture=null;
        }
        void ReleasePicture()
        {
            if(feed)feed.targetTexture=null;
            if(picture){picture.Release();UnityEngine.Object.Destroy(picture);}
            picture=null;
        }
        void DestroyInset()
        {
            if(subscribed){RenderPipelineManager.beginCameraRendering-=BeginInset;subscribed=false;}
            particles=null;feedData=null;
            HideInset();
            ReleasePicture();
            if(feed)UnityEngine.Object.Destroy(feed.gameObject);
            feed=null;
            sensor=null;optics=null;forwardMount=null;
        }
        int LayoutInset(Camera world)
        {
            var viewport=world.pixelRect;
            viewport.y=Screen.height-viewport.yMax;
            frame=plugin.Data.Layout.VideoFrame(viewport);
            // Limit GPU cost at high screen resolutions without changing the panel.
            return Mathf.Clamp(Mathf.RoundToInt(frame.width/16f),1,60);
        }
        void ShowInset(Camera world,Vector3 position,Quaternion rotation,float lens,Camera pod=null)
        {
            // One independent base camera. Do not clone the audio listener, input,
            // HUD, cockpit camera stack, or any gameplay components.
            if(!feed){
                if(feedData || picture)DestroyInset();
                var go=new GameObject("Flightview TracerCam");
                go.SetActive(false);
                feed=go.AddComponent<Camera>();
                feed.CopyFrom(world);
                feed.enabled=false;
                feed.allowHDR=true;
                feed.rect=new Rect(0,0,1,1);
                feed.allowMSAA=false;
                feed.allowDynamicResolution=false;
                feed.useOcclusionCulling=false;
                feed.depth=world.depth-2;
                var data=go.AddComponent<UniversalAdditionalCameraData>();
                feedData=data;
                data.renderType=CameraRenderType.Base;
                data.renderPostProcessing=true;
                data.requiresDepthTexture=true;
                data.requiresColorTexture=true;
                data.allowXRRendering=false;
                data.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
                var main=world.GetComponent<UniversalAdditionalCameraData>();
                if(main && main.cameraStack!=null)foreach(var layer in main.cameraStack){
                    if(!layer)continue;
                    var settings=layer.GetComponent<UniversalAdditionalCameraData>();
                    if(settings && settings.renderPostProcessing){ data.volumeLayerMask=settings.volumeLayerMask;break; }
                }
                particles=ParticlePass(data.scriptableRenderer);
                RenderPipelineManager.beginCameraRendering+=BeginInset;
                subscribed=true;
                go.SetActive(true);
            }
            int units=LayoutInset(world);
            if(!picture || picture.width!=units*16 || !picture.IsCreated()){
                ReleasePicture();
                picture=new RenderTexture(units*16,units*9,24,RenderTextureFormat.ARGBHalf);
                picture.name="TracerCam live";
                picture.filterMode=FilterMode.Bilinear;
                if(!picture.Create())throw new System.InvalidOperationException("Cannot create the inset render target.");
                feed.targetTexture=picture;
            }
            feed.cullingMask=pod?pod.cullingMask:world.cullingMask;
            feed.nearClipPlane=pod?2f:.12f;
            feed.farClipPlane=pod?pod.farClipPlane:world.farClipPlane;
            feed.transform.SetPositionAndRotation(position,rotation);
            feed.fieldOfView=pod || phase==Phase.Impact?lens:lens*.79f;
            feed.aspect=16f/9;
            feed.ResetWorldToCameraMatrix();
            feed.ResetProjectionMatrix();
            feed.ResetCullingMatrix();
            feed.enabled=true;
            if(!pod){
                lastFeed=Time.frameCount;
                lastPod=-1;
                podPicture=null;
            }
        }
        bool DrawInset()
        {
            if(Event.current.type!=EventType.Repaint)return false;
            var image=CurrentImage;
            if(!image || !image.IsCreated())return false;
            Color prev=GUI.color;
            int depth=GUI.depth;
            var matrix=GUI.matrix;
            try{
                GUI.depth=11;
                GUI.matrix=Matrix4x4.identity;
                float edge=Mathf.Max(1,Mathf.Round(Screen.height/1080f));
                GUI.color=new Color(.025f,.04f,.05f,.88f);
                GUI.DrawTexture(new Rect(frame.x-2*edge,frame.y-2*edge,frame.width+4*edge,frame.height+4*edge),Texture2D.whiteTexture);
                GUI.color=new Color(.63f,.91f,.79f,.84f);
                GUI.DrawTexture(new Rect(frame.x-edge,frame.y-edge,frame.width+2*edge,frame.height+2*edge),Texture2D.whiteTexture);
                // Keep the whole native 3:2 display visible, including its corner readouts.
                if(image!=picture){
                    GUI.color=Color.black;
                    GUI.DrawTexture(frame,Texture2D.whiteTexture);
                }
                GUI.color=Color.white;
                GUI.DrawTexture(frame,image,ScaleMode.ScaleToFit,false);
                return true;
            }finally{GUI.color=prev;GUI.depth=depth;GUI.matrix=matrix;}
        }
    }
}
