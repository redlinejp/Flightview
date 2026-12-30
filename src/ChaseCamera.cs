using System;
using UnityEngine;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        private float rollInput, yawInput, pitchInput, accelerationInput, orbitBlend;
        private Aircraft sampledAircraft;
        private float previousSpeed, sampledSpeed, previousAcceleration, sampledAcceleration, renderScale;
        private float chaseTravelZ;
        private Vector3 modelCenter;
        private Vector3 orbitEye;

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
            bool hasTarget = (targetView || Shortcuts.Held(Command.Look)) && FlightHudOverlay.SelectedPosition(plane, out target);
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
    }
}
