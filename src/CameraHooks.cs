using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Flightview
{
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
