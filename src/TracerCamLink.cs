using System;
using BepInEx;
using BepInEx.Bootstrap;

namespace Flightview
{
    // Read-only status from the optional inset plugin. Flightview lays out
    // the frame and avoids covering it with the game's floating screen.
    internal sealed class TracerCamLink
    {
        readonly FlightviewPlugin plugin;
        BaseUnityPlugin standalone;
        Func<bool> externalAuto,externalInset;

        internal TracerCamLink(FlightviewPlugin owner){plugin=owner;}

        internal void Disconnect()
        {
            standalone=null;
            externalAuto=externalInset=null;
        }
        internal void Connect()
        {
            Disconnect();
            PluginInfo info;
            if(!Chainloader.PluginInfos.TryGetValue("redlinejp.tracercam",out info) || !info.Instance)return;
            standalone=info.Instance;
            externalAuto=ReadCameraFlag("ManagesPodInset");
            externalInset=ReadCameraFlag("HasInsetFrameV1");
        }

        Func<bool> ReadCameraFlag(string name)
        {
            try{
                var property=standalone.GetType().GetProperty(name);
                var getter=property==null?null:property.GetGetMethod();
                if(getter==null || getter.IsStatic || getter.ReturnType!=typeof(bool) || getter.GetParameters().Length!=0)
                    return null;
                return (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),standalone,getter);
            }catch(Exception error){
                plugin.Notice("TracerCam "+name+" unavailable. "+error.Message);
                return null;
            }
        }
        // A failed optional callback must not abort the rest of a HUD frame.
        bool CameraFlag(ref Func<bool> read)
        {
            if(read==null)return false;
            try{return read();}
            catch(Exception error){
                read=null;
                plugin.Notice("Disconnected TracerCam status callback. "+error.Message);
                return false;
            }
        }

        internal bool Available {get{return standalone && standalone.isActiveAndEnabled;}}
        internal bool ExternalFrame {get{return Available && CameraFlag(ref externalInset);}}

        internal bool ReplacesFloatingScreen
        {
            get{
                if(!Available)return false;
                var view=CameraStateManager.i;
                if(!view || (view.currentState==view.cockpitState &&
                   (!view.cockpitCamRender || view.cockpitCamRender.isActiveAndEnabled)))return false;
                return CameraFlag(ref externalInset) || CameraFlag(ref externalAuto);
            }
        }
    }
}
