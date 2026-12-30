using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
    public enum KillFeedLocation { UpperRight, Native, Hidden }

    [BepInPlugin(Id, "Flightview", "0.5.6")]
    public sealed partial class FlightviewPlugin : BaseUnityPlugin
    {
        public const string Id = "local.flightview";
        internal static FlightviewPlugin Instance;
        internal TracerFeed Trace {get; private set;}
        private Harmony harmony;
        private ConfigEntry<bool> cameraEnabled, hudEnabled;
        private ConfigEntry<bool> novice, firstPerson, clearCockpit;
        internal ScopeSettings ScopeOptions {get;private set;}
        internal FlightShortcuts Shortcuts { get; private set; }
        private bool focused=true;
        private readonly CockpitModel cockpitModel = new CockpitModel();
        private readonly NativeHud nativeLayers = new NativeHud();
        private readonly FlightData data = new FlightData();
        internal FlightData Data {get{return data;}}
        internal bool PreviewClock {get{return showTopLeft!=null && showTopLeft.Value;}}
        internal FlightHudOverlay Instruments {get{return hud;}}
        internal static string LayoutPath {get{return System.IO.Path.Combine(Paths.ConfigPath,"local.flightview.layout");}}
        internal void Notice(string detail){Logger.LogWarning(detail);}
        private FlightHudOverlay hud;
        internal TargetingProvider Targeting = new TargetingProvider();
        internal System.Action<UnityEngine.RectTransform,TMPro.TMP_FontAsset,System.Action<bool>> TargetOptions {get;set;}
        private ConfigEntry<bool> showTopLeft, showDamageReadout;
        private ConfigEntry<KillFeedLocation> killFeed;
        private readonly FieldInfo chasePosition = AccessTools.Field(typeof(CameraChaseState), "currentPos");
        private object rearPosition;
        private readonly RunwayBank runway=new RunwayBank();
        internal readonly CrashHandoff Handoff=new CrashHandoff();
        private CameraStateManager owner;
        private Aircraft aircraft;
        private Aircraft flightAircraft;
        private bool hudOnly;
        private CameraBaseState orbitReturnView;
        private Aircraft orbitAircraft;
        private bool orbitReturnHudOnly;
        private bool orbitReturnTargetView;
        private Vector3 nativePosition;
        private Quaternion nativeRotation;
        private float nativeFov, pan, tilt;
        private Vector2 manualLook;
        private float recenterAfter;
        private Quaternion orbitRotation = Quaternion.identity;
        private bool applied, otherCamera, loggedView, targetView;

        private void Configure()
        {
            Trace = new TracerFeed(this);
            cameraEnabled = Config.Bind("View", "Camera", true, "Apply Flightview framing to the rear chase position.");
            hudEnabled = Config.Bind("View", "HUD", true, "Draw the Flightview instruments in rear chase.");
            firstPerson = Config.Bind("View", "First person HUD", true, "Draw Flightview instruments in the local aircraft cockpit.");
            clearCockpit = Config.Bind("View", "HUD only cockpit", false, "Show a forward view with Flightview instruments and hide the cockpit model.");
            clearCockpit.SettingChanged += CockpitOptionChanged;
            ScopeOptions = new ScopeSettings(Config);
            Shortcuts = new FlightShortcuts(Config){
                Reserved=(key,button)=>ControlPeers.Find(Config,key,button)};
            data.Load();
            try {
                if(System.IO.File.Exists(LayoutPath) && !data.Layout.Read(System.IO.File.ReadAllText(LayoutPath)))
                    Notice("Unrecognized Flightview layout. Using the standard instrument layout.");
            } catch(Exception ex) {Notice("Cannot read Flightview layout. "+ex.Message);}
            showTopLeft = Config.Bind("HUD", "Show top-left text", false, "Display TIME and SCORE in the top-left corner.");
            showDamageReadout = Config.Bind("HUD", "Show damage readout", false, "Show the current damage percentage as the last row of the weapon list.");
            killFeed = Config.Bind("HUD", "Kill feed", KillFeedLocation.Native, "Choose the upper-right feed, the native chat location, or hide kill notifications.");
            novice = Config.Bind("Camera", "Use Novice animation", false, "Track sideways during turns while reducing chase-camera bank.");
            if(chasePosition==null)throw new MissingFieldException("CameraChaseState", "currentPos");
            rearPosition = Enum.Parse(chasePosition.FieldType, "Back");
        }

        private void CockpitOptionChanged(object sender,EventArgs args){hudOnly=clearCockpit.Value;}

        private void ConnectCamera()
        {
            Trace.FindStandalone();
            Trace.ObserveSelections(harmony);
            Trace.Focus(focused);
            otherCamera=false;
            PluginInfo arcade;
            if (Chainloader.PluginInfos.TryGetValue("ArcadeCam", out arcade) && arcade.Instance)
            {
                ConfigEntry<bool> enabled;
                otherCamera = !arcade.Instance.Config.TryGetEntry("ArcadeCam", "EnableArcadeCam", out enabled) || enabled.Value;
                if (otherCamera) Logger.LogInfo("ArcadeCam owns the camera. Flightview HUD remains available.");
            }
        }

        private void Update()
        {
            if (hud == null) return;
            bool active=focused && !FlightviewOptions.Active && !BootHandler.IsBooting &&
                GameManager.flightControlsEnabled && !DynamicMap.mapMaximized && Time.timeScale>0 &&
                !(CameraControlUI.i && CameraControlUI.i.isOpen);
            SampleControls(active);
            if (FlightviewOptions.Active) { mapButtonOwner=null; return; }
            Aircraft local;
            if (!GameManager.GetLocalAircraft(out local) || !local || local.disabled) local = null;
            hud.SampleG(local);
            StartInCockpit(local);
            if (active && local) RunShortcuts();
        }

        // The hold gestures keep using the user's native actions. A separate
        // button goes straight to the same handler, with no synthetic input.
        private void RunShortcuts()
        {
            var input=GameManager.playerInput;
            var cam=CameraStateManager.i;
            if (!cam || !cam.followingUnit || !GameManager.IsLocalAircraft(cam.followingUnit))return;
            if (hud.Visible)
            {
                if (hud.Cockpit && Shortcuts.Pressed(Command.Cockpit)) SetHudOnly(!hudOnly);
                if (Shortcuts.Pressed(Command.Radar) && (input==null || !input.GetButton("Next Countermeasure")))
                    hud.CycleRadar();
            }
            if(!UseCamera(cam))return;
            if (Shortcuts.Pressed(Command.Track) && (input==null || !input.GetButtonDown("Center")))
                HandleChaseCenter(cam);
            if (input!=null && (input.GetButton("Switch View") || input.GetButtonUp("Switch View")))return;
            if (Shortcuts.Pressed(Command.Orbit) || (cam.currentState==cam.orbitState && Shortcuts.Pressed(Command.View)))
                SwitchViewHold(cam);
            else if (Shortcuts.Pressed(Command.View))cam.SwitchState(NextFlightView(cam));
        }

        private Aircraft mapButtonOwner;
        private bool changedMap;

        // 0.35 handles this action on button-down. Separate taps from holds
        // while the local aircraft owns the Flightview HUD, retaining the stock fallback.
        internal bool MapOrCountermeasure(Rewired.Player player, string action)
        {
            bool down = player.GetButtonDown(action);
            if (player != GameManager.playerInput) return down;
            if (FlightviewOptions.Active) { mapButtonOwner=null; return false; }
            if (!hud.Visible || !aircraft || DynamicMap.mapMaximized || Time.timeScale <= 0 ||
                !GameManager.flightControlsEnabled || (CameraControlUI.i && CameraControlUI.i.isOpen))
            {
                mapButtonOwner = null;
                return down;
            }
            if (down) { mapButtonOwner = aircraft; changedMap = false; }
            if (mapButtonOwner != aircraft) return false;
            if (!changedMap && player.GetButtonTimedPressDown(action, PlayerSettings.pressDelay))
            {
                hud.CycleRadar();
                changedMap = true;
            }
            if (!player.GetButtonUp(action)) return false;
            mapButtonOwner = null;
            if(!changedMap && player.GetButtonTimedPressUp(action,PlayerSettings.pressDelay))
            {
                hud.CycleRadar();
                changedMap=true;
            }
            return !changedMap;
        }

        private void StartInCockpit(Aircraft local)
        {
            if (!local)
            {
                flightAircraft = null;
                return;
            }
            var cam = CameraStateManager.i;
            if (flightAircraft == local || !cam || cam.followingUnit != local || !UseCamera(cam) ||
                !GameManager.flightControlsEnabled || DynamicMap.mapMaximized || !local.cockpit || local.cockpit.IsDetached()) return;
            flightAircraft = local;
            SetHudOnly(clearCockpit.Value);
            if (cam.currentState != cam.cockpitState) cam.SwitchState(cam.cockpitState);
        }

        private void SetHudOnly(bool value)
        {
            hudOnly = value;
            manualLook = Vector2.zero;
            orbitRotation = Quaternion.identity;
            recenterAfter = 0;
        }

        internal CameraBaseState NextFlightView(CameraStateManager cam)
        {
            if (cam.currentState == cam.cockpitState && !hudOnly)
            {
                return cam.chaseState;
            }
            SetHudOnly(cam.currentState == cam.chaseState && firstPerson.Value && hudEnabled.Value);
            return cam.cockpitState;
        }

        internal bool SwitchViewHold(CameraStateManager cam)
        {
            if (!cam || !UseCamera(cam) || !GameManager.flightControlsEnabled || DynamicMap.mapMaximized ||
                Time.timeScale <= 0 || (CameraControlUI.i && CameraControlUI.i.isOpen)) return false;
            if (cam.currentState == cam.orbitState)
            {
                var previous = ViewBeforeOrbit(cam);
                if (previous == null) return false;
                cam.SwitchState(previous);
                return true;
            }
            if (cam.currentState != cam.cockpitState && cam.currentState != cam.chaseState) return false;
            orbitReturnView = cam.currentState;
            orbitAircraft = cam.followingUnit as Aircraft;
            orbitReturnHudOnly = hudOnly;
            orbitReturnTargetView = targetView && cam.currentState == cam.chaseState;
            cam.SwitchState(cam.orbitState);
            return true;
        }

        internal CameraBaseState ViewBeforeOrbit(CameraStateManager cam)
        {
            if (orbitReturnView == null || !orbitAircraft || cam.followingUnit != orbitAircraft ||
                orbitAircraft.disabled || !UseCamera(cam)) return null;
            SetHudOnly(orbitReturnHudOnly);
            targetView = orbitReturnTargetView;
            return orbitReturnView;
        }

        internal void LeaveOrbit()
        {
            orbitReturnView = null;
            orbitAircraft = null;
        }

        internal Quaternion CockpitLookRotation(float pitch, float yaw, float roll)
        {
            var cam = CameraStateManager.i;
            if (!hudOnly || !cam || !UseCamera(cam) || !firstPerson.Value || !hudEnabled.Value)
                return Quaternion.Euler(pitch, yaw, roll);
            var input = GameManager.playerInput;
            if (input != null && input.GetButtonDown("Center")) SetHudOnly(true);
            var controls = input != null && GameManager.flightControlsEnabled && !DynamicMap.mapMaximized;
            UpdateManualLook(input, controls, cam.mainCamera.fieldOfView);
            return orbitRotation;
        }

        internal void Restore()
        {
            if (applied && owner && owner.mainCamera)
            {
                owner.transform.localPosition = nativePosition;
                owner.transform.localRotation = nativeRotation;
                owner.mainCamera.fieldOfView = nativeFov;
            }
            applied = false;
        }

        internal void ExitView()
        {
            Trace.Stop();
            Handoff.Restore();
            Handoff.Release();
            runway.Clear();
            mapButtonOwner = null;
            Restore();
            nativeLayers.Restore();
            cockpitModel.Restore();
            ClearViewState();
            if (hud != null) hud.Reset();
        }

        private void ClearViewState()
        {
            aircraft = null;
            owner = null;
            loggedView = targetView = false;
        }

        internal void AfterChase(CameraChaseState state, CameraStateManager cam, float zoom, float fovAdjust, bool nativeHud)
        {
            var plane = cam.followingUnit as Aircraft;
            if (cam.currentState != state || !plane || plane.disabled || !plane.rb || !plane.cockpit ||
                plane.cockpit.IsDetached() || !cam.mainCamera || !GameManager.IsLocalAircraft(plane) ||
                !rearPosition.Equals(chasePosition.GetValue(state)))
            {
                ExitView();
                return;
            }

            if (plane != aircraft || owner != cam)
            {
                bool aircraftChanged = aircraft && aircraft != plane;
                aircraft = plane;
                owner = cam;
                if (aircraftChanged) targetView = false;
                manualLook = Vector2.zero;
                pan = tilt = 0;
                orbitRotation = Quaternion.identity;
                FitAirframe(plane);
                rollInput = pitchInput = yawInput = accelerationInput = orbitBlend = 0;
                chaseTravelZ = 0;
                orbitEye = data.Look;
                hud.Reset();
            }

            if (!loggedView)
            {
                Logger.LogInfo("Rear chase active on " + plane.definition.unitName);
                loggedView = true;
            }
            if (cameraEnabled.Value && !otherCamera) MoveCamera(cam, plane, zoom, fovAdjust);
            else { targetView=false; Handoff.Cancel(); }
            // Own both states of the stock chase HUD toggle. Camera framing remains independent.
            SetHud(plane, hudEnabled.Value, false);
        }

        internal bool UseCamera(CameraStateManager cam)
        {
            return cameraEnabled.Value && !otherCamera && cam.followingUnit && GameManager.IsLocalAircraft(cam.followingUnit);
        }

        internal bool HandleChaseCenter(CameraStateManager cam)
        {
            var plane = cam.followingUnit as Aircraft;
            if (!plane || !UseCamera(cam) || cam.currentState != cam.chaseState ||
                !rearPosition.Equals(chasePosition.GetValue(cam.chaseState))) return false;
            if (GameManager.flightControlsEnabled && !DynamicMap.mapMaximized && Time.timeScale > 0 &&
                !(CameraControlUI.i && CameraControlUI.i.isOpen))
            {
                Vector3 position;
                manualLook = Vector2.zero;
                targetView = !targetView && FlightHudOverlay.SelectedPosition(plane, out position);
            }
            return true;
        }

        internal void AfterCockpit(CameraStateManager cam)
        {
            if (cam.currentState != cam.cockpitState) return;
            var plane = cam.followingUnit as Aircraft;
            if (!plane || plane.disabled || !plane.cockpit || plane.cockpit.IsDetached() || !plane.rb || !GameManager.IsLocalAircraft(plane))
            {
                ExitView();
                return;
            }
            if (aircraft != plane || cam != owner)
            {
                owner = cam;
                aircraft = plane;
                hud.Reset();
                Logger.LogInfo("First-person HUD on " + plane.definition.unitName);
            }
            if (firstPerson.Value && hudEnabled.Value && hudOnly)
            {
                cockpitModel.Hide(plane, cam.cockpitCamRender);

            }
            else cockpitModel.Restore();
            SetHud(plane, firstPerson.Value && hudEnabled.Value, true);
        }

        private void OnApplicationFocus(bool active)
        {
            focused=active;
            if(harmony==null)return;
            if(!active)SampleControls(false);
            Trace.Focus(active);
        }
    }
}
