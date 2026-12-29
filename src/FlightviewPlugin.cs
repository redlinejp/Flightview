using System;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Linq;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Outcomes;
using NuclearOption.SavedMission.Objectives;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
    public enum KillFeedLocation { UpperRight, Native, Hidden }

    [BepInPlugin(Id, "Flightview", "0.4.5")]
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
        private float rollInput, yawInput, pitchInput, accelerationInput, orbitBlend;
        private Aircraft sampledAircraft;
        private float previousSpeed, sampledSpeed, previousAcceleration, sampledAcceleration, renderScale;
        private float chaseTravelZ;
        private Vector3 modelCenter;
        private Vector3 orbitEye;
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

        private sealed class SelectHold
        {
            internal Aircraft Plane;
            internal Unit Target;
            internal CameraStateManager Camera;
            internal bool FromCockpit;
            internal Vector3 CockpitLook;
            internal Vector2 ManualLook;
            internal float CockpitFoV, DesiredFoV;
            internal float Pan, Tilt, Blend, RecenterDelay;
            internal Quaternion Rotation;
            internal Vector3 Eye;
        }

        private SelectHold selectHold;
        private int releasedSelectFrame = -1;
        private static readonly FieldInfo CockpitPan = AccessTools.Field(typeof(CameraCockpitState), "panView");
        private static readonly FieldInfo CockpitTilt = AccessTools.Field(typeof(CameraCockpitState), "tiltView");
        private static readonly FieldInfo CockpitZoom = AccessTools.Field(typeof(CameraCockpitState), "FOVAdjustment");

        private void Awake()
        {
            Instance = this;
            Trace = new TracerFeed(this);
            cameraEnabled = Config.Bind("View", "Camera", true, "Apply Flightview framing to the rear chase position.");
            hudEnabled = Config.Bind("View", "HUD", true, "Draw the Flightview instruments in rear chase.");
            firstPerson = Config.Bind("View", "First person HUD", true, "Draw Flightview instruments in the local aircraft cockpit.");
            clearCockpit = Config.Bind("View", "HUD only cockpit", false, "Show a forward view with Flightview instruments and hide the cockpit model.");
            clearCockpit.SettingChanged += delegate { hudOnly = clearCockpit.Value; };
            ScopeOptions = new ScopeSettings(Config);
            Shortcuts = new FlightShortcuts(Config){Reserved=TracerShortcut};
            data.Load();
            try {
                if(System.IO.File.Exists(LayoutPath) && !data.Layout.Read(System.IO.File.ReadAllText(LayoutPath)))
                    Notice("Unrecognized Flightview layout. Using the standard instrument layout.");
            } catch(Exception ex) {Notice("Cannot read Flightview layout. "+ex.Message);}
            hud = new FlightHudOverlay(data, transform);
            showTopLeft = Config.Bind("HUD", "Show top-left text", false, "Display TIME and SCORE in the top-left corner.");
            showDamageReadout = Config.Bind("HUD", "Show damage readout", false, "Show the current damage percentage as the last row of the weapon list.");
            killFeed = Config.Bind("HUD", "Kill feed", KillFeedLocation.Native, "Choose the upper-right feed, the native chat location, or hide kill notifications.");
            novice = Config.Bind("Camera", "Use Novice animation", false, "Track sideways during turns while reducing chase-camera bank.");
            rearPosition = Enum.Parse(chasePosition.FieldType, "Back");
            harmony = new Harmony(Id);
            harmony.PatchAll(typeof(FlightviewPlugin).Assembly);
            Logger.LogInfo("Flightview 0.4.5 ready. Native HUD integration enabled.");
        }

        // TracerCam also checks Flightview before accepting a shortcut. Read
        // its live configuration only on capture and save, in either load order.
        private static bool TracerShortcut(KeyboardShortcut key)
        {
            PluginInfo info;
            if(!Chainloader.PluginInfos.TryGetValue("redlinejp.tracercam",out info) || !info.Instance)return false;
            foreach(var entry in info.Instance.Config){
                var other=entry.Value as ConfigEntry<KeyboardShortcut>;
                if(other!=null && ShortcutEditor.SameChord(key,other.Value))return true;
            }
            return false;
        }

        private void Start()
        {
            Trace.FindStandalone();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-flightview-test-flight") >= 0)
                StartCoroutine(StartTestFlight());
            PluginInfo arcade;
            if (Chainloader.PluginInfos.TryGetValue("ArcadeCam", out arcade) && arcade.Instance)
            {
                ConfigEntry<bool> enabled;
                otherCamera = !arcade.Instance.Config.TryGetEntry("ArcadeCam", "EnableArcadeCam", out enabled) || enabled.Value;
                if (otherCamera) Logger.LogInfo("ArcadeCam owns the camera. Flightview HUD remains available.");
            }
        }

        private IEnumerator StartTestFlight()
        {
            while (MainMenu.State != MainMenu.LoadingState.Loaded || !NetworkManagerNuclearOption.i)
                yield return null;
            const string title = "Tutorial 3 - Targeting and Weapons";
            var key = MissionGroup.Tutorial.GetMissions().FirstOrDefault(k => k.Name == title);
            Mission mission;
            string error;
            if (key.Name != title || !key.TryLoad(out mission, out error))
            {
                Logger.LogError("Could not load the offline test mission " + title);
                yield break;
            }
            var player = mission.aircraft.FirstOrDefault(a => a.playerControlled);
            if (player != null)
            {
                var contact = mission.vehicles.FirstOrDefault(v => !string.IsNullOrEmpty(v.faction) && v.faction != player.faction);
                if (contact != null)
                {
                    var p = contact.globalPosition;
                    player.globalPosition = new GlobalPosition(p.x, p.y + 700, p.z - 2800);
                    player.rotation = Quaternion.LookRotation(new Vector3(0, -.025f, 1));
                }
            }
            for (int i = 0; i < mission.objectives.Count; i++)
            {
                var dialogue = mission.objectives[i] as DialogueBoxSavedObjective;
                if (dialogue != null)
                    mission.objectives[i] = new NoSavedObjective { UniqueName = dialogue.UniqueName, Faction = dialogue.Faction,
                        DisplayName = dialogue.DisplayName, Hidden = dialogue.Hidden, Outcomes = dialogue.Outcomes };
            }
            for (int i = 0; i < mission.outcomes.Count; i++)
                if (mission.outcomes[i] is ShowMessageSavedOutcome)
                    mission.outcomes[i] = new NoSavedOutcome { UniqueName = mission.outcomes[i].UniqueName };
            MissionManager.SetMission(mission, false);
            NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline, GameState.SinglePlayer, mission.MapKey));
            Logger.LogInfo("Requested offline test flight at " + Time.realtimeSinceStartup.ToString("F1") + " seconds.");
            Aircraft local;
            while (!GameManager.GetLocalAircraft(out local) || !local) yield return null;
            local.SetGear(false);
            Logger.LogInfo("Offline test cockpit ready at " + Time.realtimeSinceStartup.ToString("F1") + " seconds.");
        }

        private void Update()
        {
            if (hud == null) return;
            bool active=focused && !FlightviewOptions.Active && !BootHandler.IsBooting &&
                GameManager.flightControlsEnabled && !DynamicMap.mapMaximized && Time.timeScale>0 &&
                !(CameraControlUI.i && CameraControlUI.i.isOpen);
            Shortcuts.Sample(active,Time.frameCount);
            if (FlightviewOptions.Active) { mapButtonOwner=null; return; }
            Aircraft local;
            if (!GameManager.GetLocalAircraft(out local) || !local || local.disabled) local = null;
            hud.SampleG(local);
            StartInCockpit(local);
            Targeting.Tick();
            UpdateSelectHold();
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
                if (aircraft && owner && Targeting.Enabled && !Targeting.NativeMapActive && Shortcuts.Pressed(Command.Select) &&
                    (input==null || (!input.GetButton("Select") && !input.GetButtonUp("Select")))) SelectTap();
                if (Targeting.Enabled && ((input!=null && input.GetButtonTimedPressDown("Next Weapon",PlayerSettings.pressDelay)) ||
                    (Shortcuts.Pressed(Command.Multi) && (input==null || !input.GetButton("Next Weapon")))))
                    Targeting.ToggleMulti();
                if (Shortcuts.Pressed(Command.Radar) && (input==null || !input.GetButton("Next Countermeasure")))
                    hud.CycleRadar();
            }
            if(!UseCamera(cam))return;
            if (Shortcuts.Pressed(Command.Track) && (input==null || !input.GetButtonDown("Center")))
                HandleChaseCenter(cam);
            if (input!=null && Targeting.Enabled && !Targeting.NativeMapActive && Shortcuts.Pressed(Command.Follow) &&
                !input.GetButton("Select")) BeginSelectHold();
            if (selectHold!=null || (input!=null && (input.GetButton("Switch View") || input.GetButtonUp("Switch View"))))return;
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

        internal bool BeginSelectHold()
        {
            var cam = CameraStateManager.i;
            if (!cam || !UseCamera(cam) || !GameManager.flightControlsEnabled || Time.timeScale <= 0 ||
                (CameraControlUI.i && CameraControlUI.i.isOpen)) return false;
            bool cockpit = cam.currentState == cam.cockpitState;
            if (!cockpit && (cam.currentState != cam.chaseState || !rearPosition.Equals(chasePosition.GetValue(cam.chaseState))))
                return false;
            var plane = cam.followingUnit as Aircraft;
            if (!plane || !plane.weaponManager || plane.disabled) return false;
            if (selectHold != null) return true;
            Unit target = FlightHudOverlay.Selected(plane);
            Vector3 position;
            if (!FlightHudOverlay.TrackedPosition(plane, target, out position)) return true;
            var hold = new SelectHold { Camera = cam, Plane = plane, Target = target, FromCockpit = cockpit,
                Pan = pan, Tilt = tilt, Blend = orbitBlend, ManualLook = manualLook, Rotation = orbitRotation, Eye = orbitEye,
                RecenterDelay = Mathf.Max(0, recenterAfter - Time.unscaledTime) };
            if (cockpit)
            {
                var state = cam.cockpitState;
                hold.CockpitLook = new Vector3((float)CockpitPan.GetValue(state), (float)CockpitTilt.GetValue(state),
                    (float)CockpitZoom.GetValue(state));
                hold.CockpitFoV = cam.mainCamera.fieldOfView;
                hold.DesiredFoV = cam.desiredFOV;
                cam.SwitchState(cam.chaseState);
            }
            selectHold = hold;
            return true;
        }

        private static bool FollowHeld(Rewired.Player player,string action)
        {
            return player.GetButton(action) || Instance.Shortcuts.Held(Command.Follow);
        }

        private void UpdateSelectHold()
        {
            var hold = selectHold;
            if (hold == null) return;
            var cam = hold.Camera;
            bool sameView = cam && cam == CameraStateManager.i && cam.currentState == cam.chaseState &&
                hold.Plane && !hold.Plane.disabled && cam.followingUnit == hold.Plane;
            Vector3 position;
            if (sameView && Targeting.Enabled && UseCamera(cam) && GameManager.flightControlsEnabled &&
                Time.timeScale > 0 && !DynamicMap.mapMaximized && GameManager.playerInput != null &&
                FollowHeld(GameManager.playerInput,"Select") &&
                FlightHudOverlay.TrackedPosition(hold.Plane, hold.Target, out position)) return;

            selectHold = null;
            releasedSelectFrame = Time.frameCount;
            if (!sameView) return;
            if (hold.FromCockpit)
            {
                bool mapOpen = DynamicMap.mapMaximized;
                cam.SwitchState(cam.cockpitState);
                if (mapOpen && DynamicMap.i) DynamicMap.i.Maximize();
                cam.desiredFOV = hold.DesiredFoV;
                CockpitPan.SetValue(cam.cockpitState, hold.CockpitLook.x);
                CockpitTilt.SetValue(cam.cockpitState, hold.CockpitLook.y);
                CockpitZoom.SetValue(cam.cockpitState, hold.CockpitLook.z);
                cam.mainCamera.fieldOfView = hold.CockpitFoV;
                manualLook = hold.ManualLook; orbitRotation = hold.Rotation; recenterAfter = Time.unscaledTime + hold.RecenterDelay;
            }
            else
            {
                pan = hold.Pan; tilt = hold.Tilt; orbitBlend = hold.Blend;
                recenterAfter = Time.unscaledTime + hold.RecenterDelay;
                orbitRotation = hold.Rotation; orbitEye = hold.Eye;
            }
        }

        internal bool SelectTap()
        {
            if(selectHold!=null || releasedSelectFrame==Time.frameCount)return true;
            return Targeting.Enabled && !Targeting.NativeMapActive && Targeting.Cycle();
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
            aircraft = null;
            owner = null;
            loggedView = targetView = false;
            selectHold = null;
            if (hud != null) hud.Reset();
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

        private void SetHud(Aircraft plane, bool enabled, bool cockpit)
        {
            hud.Visible = enabled && !FlightviewOptions.Active && !BootHandler.IsBooting && GameManager.flightControlsEnabled && !DynamicMap.mapMaximized &&
                Time.timeScale > 0 && !(CameraControlUI.i && CameraControlUI.i.isOpen);
            hud.Cockpit = cockpit;
            hud.ShowForwardCue = cockpit && hudOnly;
            hud.SetWorldView(hud.Visible ? plane : null, hud.Visible ? owner.mainCamera : null);
            if (!hud.Visible) { hud.StoreDisplay.Hide(); nativeLayers.Restore(); return; }
            nativeLayers.Hide(!cockpit);
            hud.Refresh(plane, showDamageReadout.Value);
            hud.StoreDisplay.Update(plane, owner.mainCamera);
        }


        internal static Bounds AirframeBounds(Aircraft plane, UnitDefinition definition)
        {
            // Mesh collider corners are evaluated in aircraft space even if the aircraft is banked.
            // World-aligned renderer bounds expand in a turn and would change the fit.
            var bounds = new Bounds();
            bool found = false;
            var body = plane.rb ? plane.rb : plane.GetComponent<Rigidbody>();
            foreach (var collider in plane.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger || !collider.enabled || collider.attachedRigidbody != body) continue;
                var mesh = collider as MeshCollider;
                var box = collider as BoxCollider;
                Bounds part;
                if (mesh && mesh.sharedMesh) part = mesh.sharedMesh.bounds;
                else if (box) part = new Bounds(box.center, box.size);
                else continue;
                var toPlane = plane.transform.worldToLocalMatrix * collider.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var vertex = new Vector3((i & 1) == 0 ? part.min.x : part.max.x,
                        (i & 2) == 0 ? part.min.y : part.max.y, (i & 4) == 0 ? part.min.z : part.max.z);
                    var point = toPlane.MultiplyPoint3x4(vertex);
                    if (found) bounds.Encapsulate(point);
                    else { bounds = new Bounds(point, Vector3.zero); found = true; }
                }
            }
            float length = Mathf.Max(definition.length, bounds.size.z);
            float width = Mathf.Max(definition.width, bounds.size.x);
            var center = found && bounds.size.z >= length * .65f ? bounds.center : body ? body.centerOfMass : Vector3.zero;
            return new Bounds(center, new Vector3(width, bounds.size.y, length));
        }

        private void FitAirframe(Aircraft plane)
        {
            var bounds = AirframeBounds(plane, plane.definition);
            float length = bounds.size.z, width = bounds.size.x;
            renderScale = Mathf.Max(width, length * .62f);
            if (renderScale <= 0) renderScale = 0.1f;
            modelCenter = bounds.center;
            Logger.LogInfo(string.Format("Airframe fit {0}: {1:F1} m length, {2:F1} m width, center {3}, airframe scale {4:F4}.",
                plane.definition.unitName, length, width, modelCenter, renderScale));
        }

        private void UpdateManualLook(Rewired.Player input, bool controls, float fov)
        {
            if (controls && !Cursor.visible && Time.timeScale > 0 && !(CameraControlUI.i && CameraControlUI.i.isOpen))
            {
                var axes = new Vector2(input.GetAxis("Pan View"), input.GetAxis("Tilt View"));
                if (axes.sqrMagnitude > .0001f)
                {
                    float rate = Mathf.Min(fov / 20f, 1f) * 90f * PlayerSettings.viewSensitivity * Time.unscaledDeltaTime;
                    manualLook.x = Mathf.DeltaAngle(0, manualLook.x + axes.x * rate);
                    float pitchStep = axes.y * rate * (PlayerSettings.viewInvertPitch ? -1f : 1f);
                    manualLook.y = Mathf.Clamp(manualLook.y + pitchStep, -89f, 89f);
                    // Bridge short gaps between mouse samples before starting the return.
                    recenterAfter = Time.unscaledTime + .10f;
                }
                else if (Time.unscaledTime >= recenterAfter)
                {
                    manualLook *= Mathf.Exp(-8f * Time.unscaledDeltaTime);
                    if (manualLook.sqrMagnitude < .0025f) manualLook = Vector2.zero;
                }
            }
            float smoothing = 5f * Time.unscaledDeltaTime / Mathf.Max(.01f, PlayerSettings.viewSmoothing);
            orbitRotation = Quaternion.Slerp(orbitRotation, Quaternion.Euler(manualLook.y, manualLook.x, 0), 1f - Mathf.Exp(-smoothing));
        }

        internal void SampleAircraftMotion(Aircraft plane)
        {
            if (!GameManager.IsLocalAircraft(plane)) return;
            if (sampledAircraft != plane)
            {
                sampledAircraft = plane;
                previousSpeed = sampledSpeed = plane.speed;
                previousAcceleration = sampledAcceleration = 0;
                return;
            }
            previousSpeed = sampledSpeed;
            sampledSpeed = plane.speed;
            float step = Time.fixedDeltaTime;
            previousAcceleration = sampledAcceleration;
            float accel = Mathf.Clamp((sampledSpeed - previousSpeed) / (step * 9.80665f), -1f, 1f);
            sampledAcceleration = Mathf.MoveTowards(sampledAcceleration, accel, step / data.RollTime);
        }

        private static float PhysicsBlend
        {
            get { return Mathf.Clamp01((float)(Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime); }
        }

        internal float DisplaySpeed(Aircraft plane)
        {
            return sampledAircraft == plane ? Mathf.Lerp(previousSpeed, sampledSpeed, PhysicsBlend) : plane.speed;
        }

        private void MoveCamera(CameraStateManager cam, Aircraft plane, float zoom, float fovAdjust)
        {
            nativePosition = cam.transform.localPosition;
            nativeRotation = cam.transform.localRotation;
            nativeFov = cam.mainCamera.fieldOfView;
            applied = true;
            float dt = Time.deltaTime;
            float scale = renderScale;
            var flight = plane.GetInputs();
            float roll = flight == null ? 0 : Mathf.Clamp(flight.roll, -1, 1);
            float pitch = flight == null ? 0 : Mathf.Clamp(flight.pitch, -1, 1);
            float yaw = flight == null ? 0 : Mathf.Clamp(flight.yaw, -1, 1);
            rollInput = Mathf.MoveTowards(rollInput, roll, dt / data.RollTime);
            yawInput = Mathf.MoveTowards(yawInput, yaw, dt / data.YawTime);
            pitchInput = Mathf.MoveTowards(pitchInput, pitch, dt / data.RollTime);
            accelerationInput = sampledAircraft == plane ? Mathf.Lerp(previousAcceleration, sampledAcceleration, PhysicsBlend) : 0f;

            bool lateralTracking = novice.Value;
            float throttleTravel = Mathf.Abs(accelerationInput);
            // Ease the response at high acceleration and filter it at the native chase follow rate.
            float travel = throttleTravel * (1.36f - .36f * throttleTravel);
            float travelLimit = accelerationInput >= 0 ? -.426f : lateralTracking ? .106f : .266f;
            float followRate = 3f / Mathf.Max(.01f, PlayerSettings.viewSmoothing);
            chaseTravelZ = Mathf.Lerp(chaseTravelZ, travelLimit * travel, 1f - Mathf.Exp(-followRate * dt));

            float air=runway.AirWeight(plane,dt);
            float bankInput=rollInput*air;
            var chaseEye = data.Chase + new Vector3(0, 0, chaseTravelZ);
            float noseDown = Mathf.Max(0, -pitchInput);
            Quaternion chaseRotation;
            if (lateralTracking)
            {
                chaseEye.x -= .64f * bankInput;
                chaseRotation = Quaternion.Euler(0, 1.6f * bankInput, -8f * bankInput - .36f * noseDown * air);
            }
            else
            {
                float yawAmount = Mathf.Abs(yawInput);
                float yawShift = yawInput * (.079f + yawAmount * (.029f - .055f * yawAmount));
                chaseEye.x += yawShift;
                chaseEye.y += pitchInput * (pitchInput < 0 ? .16f : .053f);
                float bank = Mathf.Abs(rollInput);
                float bankAngle = -10f * bankInput * (1f + bank * (1f - bank));
                chaseRotation = Quaternion.Euler(-.39f * noseDown, -2.3f * yawShift, bankAngle);
            }
            var craft = RunwayBank.Attitude(plane.transform.rotation,air);
            var center = plane.transform.TransformPoint(modelCenter);
            var input = GameManager.playerInput;
            bool controls = GameManager.flightControlsEnabled && !DynamicMap.mapMaximized && input != null;
            float vertical = 2 * Mathf.Atan(Mathf.Tan(data.HorizontalFov * Mathf.Deg2Rad * 0.5f) / Mathf.Max(0.1f, cam.mainCamera.aspect)) * Mathf.Rad2Deg;
            float chaseFov = Mathf.Clamp(vertical + fovAdjust, 10, 130);
            Vector3 target = Vector3.zero;
            bool hasTarget = selectHold != null
                ? FlightHudOverlay.TrackedPosition(plane, selectHold.Target, out target)
                : (targetView || Shortcuts.Held(Command.Look)) && FlightHudOverlay.SelectedPosition(plane, out target);
            if (!hasTarget) targetView = false;
            bool focus = controls && hasTarget;
            float ease = 1 - Mathf.Exp(-dt * 8);
            if (focus)
            {
                var relative = Quaternion.Inverse(craft) * (target - center).normalized;
                pan = Mathf.LerpAngle(pan, Mathf.Atan2(relative.x, relative.z) * Mathf.Rad2Deg, ease);
                tilt = Mathf.LerpAngle(tilt, -Mathf.Asin(Mathf.Clamp(relative.y, -1, 1)) * Mathf.Rad2Deg, ease);
                orbitRotation = Quaternion.Euler(tilt, pan, 0);
            }
            else
            {
                UpdateManualLook(input, controls, chaseFov);
                var angles = orbitRotation.eulerAngles;
                pan = Mathf.DeltaAngle(0, angles.y);
                tilt = Mathf.DeltaAngle(0, angles.x);
            }
            float orbitWeight = focus || (Time.unscaledTime < recenterAfter && manualLook.sqrMagnitude > 0)
                ? 1f : Mathf.Clamp01(manualLook.magnitude / 8f);
            orbitBlend = Mathf.MoveTowards(orbitBlend, orbitWeight, dt * 4);
            orbitEye = Vector3.Lerp(orbitEye, focus ? data.Focus : data.Look, ease);
            var eye = Vector3.Lerp(chaseEye, data.OrbitPivot + orbitRotation * (orbitEye - data.OrbitPivot), orbitBlend);
            // An orbit about a pitched aircraft can bank even after the
            // airframe has levelled out. Remove any remaining tilt about the
            // final view axis without steering the look direction.
            var rotation = RunwayBank.Attitude(craft * Quaternion.Slerp(chaseRotation, orbitRotation, orbitBlend),air);
            var offset = craft * eye * scale * (1 + Mathf.Clamp(zoom, 0, 10));
            RaycastHit hit;
            float length = offset.magnitude;
            if (length > 0 && Physics.SphereCast(center, 0.3f, offset / length, out hit, length, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore))
                offset *= Mathf.Clamp01((hit.distance - 0.2f) / length);
            cam.transform.SetPositionAndRotation(center + offset, rotation);
            cam.mainCamera.fieldOfView = chaseFov;
            Handoff.Note(cam,plane);
        }

        // Only the local rear view can opt into the native 3D instrument update.
        // Never rewrite the camera manager's actual mode or touch a spectator.
        internal bool OwnsHud
        {
            get
            {
                return hud != null && hud.Visible && !FlightviewOptions.Active && owner && owner == CameraStateManager.i &&
                    aircraft && !aircraft.disabled && owner.followingUnit == aircraft &&
                    (owner.currentState == owner.chaseState || owner.currentState == owner.cockpitState) &&
                    GameManager.IsLocalAircraft(aircraft) && GameManager.flightControlsEnabled &&
                    !DynamicMap.mapMaximized && Time.timeScale > 0 &&
                    !(CameraControlUI.i && CameraControlUI.i.isOpen);
            }
        }

        internal bool RearHud { get { return OwnsHud && owner.currentState == owner.chaseState; } }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Repaint && OwnsHud)
            {
                hud.InsetVisible=Trace.Paint() || (data.Layout.TraceEnabled && Trace.ExternalFrame);
                if(data.Layout.Targets==TargetPlacement.Follow)
                    nativeLayers.MessageBounds(hud.FeedPixels,killFeed.Value);
                hud.Draw(aircraft, owner.mainCamera, showTopLeft.Value);
            }
        }

        private void OnDestroy()
        {
            Targeting.Reset();
            ExitView();
            Handoff.Cancel();
            nativeLayers.RestoreFeed();
            if (harmony != null) harmony.UnpatchSelf();
            if (hud != null) hud.Dispose();
            data.Dispose();
            Instance = null;
        }

        private void OnApplicationFocus(bool active){focused=active;if(!active && Shortcuts!=null)Shortcuts.Sample(false,Time.frameCount);if(Trace!=null)Trace.Focus(active);}
        private void OnDisable(){if(Trace!=null)Trace.Stop();}
        private void LateUpdate()
        {
            Trace.Retire();
            // A paused camera need not receive UpdateState. Retire its two
            // canvases without dropping the last loadout or pilot selections.
            if(FlightviewOptions.Active && hud!=null && hud.Visible){
                hud.Visible=false;
                hud.SetWorldView(null,null);
                hud.StoreDisplay.Hide();
                nativeLayers.Restore();
            }
            if (!OwnsHud || !PhysicalLayer.PhysicalMode) PhysicalLayer.Restore();
            if (hudEnabled.Value && killFeed.Value != KillFeedLocation.Native) nativeLayers.MoveFeed(killFeed.Value == KillFeedLocation.Hidden);
            else nativeLayers.RestoreFeed();
        }
    }

    [HarmonyPatch(typeof(Aircraft), "FixedUpdate")]
    internal static class AircraftMotionSample
    {
        private static void Postfix(Aircraft __instance) { FlightviewPlugin.Instance.SampleAircraftMotion(__instance); }
    }

    [HarmonyPatch(typeof(CameraChaseState), "UpdateState")]
    internal static class ChaseUpdate
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var buttonDown = AccessTools.Method(typeof(Rewired.Player), "GetButtonDown", new[] { typeof(string) });
            var handleCenter = AccessTools.Method(typeof(ChaseUpdate), "CenterPressed");
            bool centerAction = false, matched = false;
            foreach (var instruction in instructions)
            {
                if (centerAction && instruction.Calls(buttonDown))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = handleCenter;
                    matched = true;
                }
                centerAction = instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, "Center");
                yield return instruction;
            }
            if (!matched) throw new MissingMethodException("Native chase Center action changed.");
        }

        private static bool CenterPressed(Rewired.Player input, string action, CameraStateManager cam)
        {
            return input.GetButtonDown(action) && !FlightviewPlugin.Instance.HandleChaseCenter(cam);
        }

        private static void Prefix() { FlightviewPlugin.Instance.Restore(); }
        private static void Postfix(CameraChaseState __instance, CameraStateManager __0, float ___viewDistAdjust, float ___FOVAdjustment, bool ___showHUD)
        {
            FlightviewPlugin.Instance.AfterChase(__instance, __0, ___viewDistAdjust, ___FOVAdjustment, ___showHUD);
        }
    }

    // At this point the host has already run UpdateState, with its own
    // changing pivot and field of view, and has not shifted the world yet.
    [HarmonyPatch(typeof(CameraStateManager), "CheckOriginShift")]
    internal static class RenderHandoff
    {
        private static void Prefix(CameraStateManager __instance)
        {
            FlightviewPlugin.Instance.Handoff.Render(__instance,Time.deltaTime);
        }
    }

    [HarmonyPatch(typeof(CameraStateManager), "SwitchState")]
    internal static class ReleaseHandoff
    {
        private static void Prefix()
        {
            FlightviewPlugin.Instance.Handoff.Restore();
        }
    }

    [HarmonyPatch(typeof(CameraChaseState), "LeaveState")]
    internal static class ChaseLeave
    {
        private static void Prefix() { FlightviewPlugin.Instance.ExitView(); }
    }
}
