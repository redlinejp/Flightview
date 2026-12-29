using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

namespace Flightview
{
    // The stock ChangeState routines do the cockpit's shake cleanup and
    // the editor checks. Replace only their choice of destination.
    [HarmonyPatch(typeof(CameraCockpitState), "ChangeState")]
    internal static class CockpitChange
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            return CockpitUpdate.ReplaceView(code, "orbitState", "FirstExternal");
        }
    }

    [HarmonyPatch(typeof(CameraChaseState), "ChangeState")]
    internal static class ChaseChange
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            return CockpitUpdate.ReplaceView(code, "TVState", "AfterExternal");
        }
    }

    [HarmonyPatch(typeof(CameraStateManager), "LateUpdate")]
    internal static class ViewHold
    {
        static void Prefix() { FlightviewPlugin.Instance.Handoff.Restore(); }

        [HarmonyPriority(Priority.Last)]
        static void Postfix(CameraStateManager __instance)
        {
            var plugin=FlightviewPlugin.Instance;
            if(plugin && plugin.Trace!=null)plugin.Trace.Compose(__instance);
        }

        // By the time the game calls ToggleMenu it has already latched
        // isHoldingSwitchKey. Replacing the earlier timed button check would
        // turn the eventual key-up into a second camera change.
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var toggle = AccessTools.Method(typeof(CameraControlUI), "ToggleMenu", Type.EmptyTypes);
            int matches = 0;
            foreach (var ins in code)
            {
                if (ins.Calls(toggle))
                {
                    ++matches;
                    ins.opcode = OpCodes.Call;
                    ins.operand = AccessTools.Method(typeof(ViewHold), "Toggle");
                }
                yield return ins;
            }
            if (matches != 1) throw new MissingMethodException("Camera picker action changed.");
        }

        static void Toggle(CameraControlUI menu)
        {
            if (!FlightviewPlugin.Instance.SwitchViewHold(CameraStateManager.i)) menu.ToggleMenu();
        }
    }

    [HarmonyPatch(typeof(PilotPlayerState), "PlayerControls")]
    internal static class MapButton
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var down = AccessTools.Method(typeof(Rewired.Player), "GetButtonDown", new[] {typeof(string)});
            bool next = false;
            int count = 0;
            foreach (var ins in code)
            {
                if (next && ins.Calls(down))
                {
                    ++count;
                    ins.opcode = OpCodes.Call;
                    ins.operand = AccessTools.Method(typeof(MapButton), "Tapped");
                }
                next = ins.opcode == OpCodes.Ldstr && Equals(ins.operand, "Next Countermeasure");
                yield return ins;
            }
            if (count != 1) throw new MissingMethodException("Countermeasure selection binding changed.");
        }
        static bool Tapped(Rewired.Player input, string action)
        {
            return FlightviewPlugin.Instance.MapOrCountermeasure(input, action);
        }
    }
}
