using System;
using HarmonyLib;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        // Configuration lives for the plugin's lifetime. HUD objects, native
        // hooks and pilot listeners are owned by one enabled interval only.
        private bool configured, started, disposed;

        private void Awake()
        {
            try{
                Configure();
                configured=true;
                Instance=this;
            }catch(Exception error){
                FailStartup(error);
            }
        }

        private void OnEnable()
        {
            if(!configured){enabled=false;return;}
            if(harmony!=null)return;
            try{
                harmony=new Harmony(Id);
                hud=new FlightHudOverlay(data,transform);
                harmony.PatchAll(typeof(FlightviewPlugin).Assembly);
                MenuGuard.Install(harmony);
                if(started)ConnectCamera();
                Logger.LogInfo("Flightview 0.5.6 ready. Native HUD integration enabled.");
            }catch(Exception error){
                FailStartup(error);
            }
        }

        private void Start()
        {
            if(harmony==null || started)return;
            started=true;
            try{
                // BepInEx has loaded optional companions by the first frame.
                ConnectCamera();
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"-flightview-test-flight")>=0)
                    StartCoroutine(StartTestFlight());
            }catch(Exception error){
                FailStartup(error);
            }
        }

        private void FailStartup(Exception error)
        {
            Deactivate();
            if(!configured)DisposeConfiguration();
            enabled=false;
            Logger.LogError("Flightview startup failed. "+error);
        }

        private void OnDisable(){Deactivate();}

        // Losing a cockpit, scene object or companion during shutdown must
        // not strand another subsystem or leave patches on the next flight.
        private void Release(Action cleanup)
        {
            try{cleanup();}
            catch(Exception error){Logger.LogWarning("Could not release "+cleanup.Method.Name+". "+error);}
        }

        private void Deactivate()
        {
            var patches=harmony;
            if(patches==null)return;
            harmony=null;
            Release(patches.UnpatchSelf);
            Release(StopAllCoroutines);
            Release(PilotSelections.Remove);
            Release(()=>SampleControls(false));
            Release(()=>Trace.Focus(false));
            Release(Handoff.Cancel);
            Release(Restore);
            Release(Targeting.Reset);
            Release(nativeLayers.Restore);
            Release(nativeLayers.RestoreFeed);
            Release(NativeHud.ReleaseUnusedGroups);
            Release(cockpitModel.Restore);
            runway.Clear();
            mapButtonOwner=null;
            changedMap=false;
            LeaveOrbit();
            ClearViewState();
            suppressedFrame=-1;
            if(hud!=null){
                Release(hud.Reset);
                Release(hud.Dispose);
                hud=null;
            }
        }

        private void DisposeConfiguration()
        {
            if(disposed)return;
            disposed=true;
            configured=false;
            if(Instance==this)Instance=null;
            if(clearCockpit!=null)clearCockpit.SettingChanged-=CockpitOptionChanged;
            Release(data.Dispose);
        }

        private void OnDestroy()
        {
            Deactivate();
            DisposeConfiguration();
        }
    }
}
