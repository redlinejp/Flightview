using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    // Keep the game's targeting components running under its normal canvases.
    // Changing Image.enabled would break CombatHUD's target-pick filter.
    internal sealed partial class NativeHud
    {
        private static readonly FieldInfo FlightCanvas = AccessTools.Field(typeof(FlightHud), "canvas");
        private static readonly FieldInfo KillText = AccessTools.Field(typeof(MessageUI), "killFeedText");
        private static readonly FieldInfo Background = AccessTools.Field(typeof(MessageUI), "backgroundImage");
        private static readonly FieldInfo KillQueue = AccessTools.Field(typeof(MessageUI), "killFeed");
        private static readonly FieldInfo RadioQueue = AccessTools.Field(typeof(MessageUI), "messageFeed");
        private static readonly FieldInfo ChatBoxField = AccessTools.Field(typeof(MessageUI), "chat");
        private readonly LegacyInstruments flight = new LegacyInstruments();
        private readonly Layer map = new Layer();
        private TextMeshProUGUI feedText;
        private RectTransform feedPanel, chatCanvas;
        private LayoutElement feedLayout;
        private VerticalLayoutGroup feedGroup;
        private Image sourceBackground, feedBackground;
        private RectOffset originalPadding;
        private MessageFeed killQueue, radioQueue;
        private ChatBox chat;
        private bool hidChatBacking;
        private float chatAlpha;
        private Vector2 anchorsMin, anchorsMax, pivot, position, size;
        private TextAlignmentOptions textAlignment;
        private TextAnchor childAlignment;
        private bool createdLayout, ignoredLayout;

        private readonly Layer hiddenFeed = new Layer();

        internal void MoveFeed(bool hidden)
        {
            var text = MessageUI.i ? KillText.GetValue(MessageUI.i) as TextMeshProUGUI : null;
            if (!text || text != feedText)
            {
                RestoreFeed();
                if (!text || !text.canvas) return;
                var panel = text.rectTransform.parent as RectTransform;
                var group = panel ? panel.GetComponent<VerticalLayoutGroup>() : null;
                if (!group) return;
                feedText = text;
                feedPanel = panel;
                feedGroup = group;
                sourceBackground = Background.GetValue(MessageUI.i) as Image;
                killQueue = KillQueue.GetValue(MessageUI.i) as MessageFeed;
                radioQueue = RadioQueue.GetValue(MessageUI.i) as MessageFeed;
                chat = ChatBoxField.GetValue(MessageUI.i) as ChatBox;
                chatCanvas = text.canvas.rootCanvas.transform as RectTransform;
                anchorsMin = panel.anchorMin; anchorsMax = panel.anchorMax;
                pivot = panel.pivot; position = panel.anchoredPosition; size = panel.sizeDelta;
                textAlignment = text.alignment; childAlignment = group.childAlignment;
                originalPadding = group.padding;
                feedLayout = panel.GetComponent<LayoutElement>();
                createdLayout = !feedLayout;
                if (createdLayout) feedLayout = panel.gameObject.AddComponent<LayoutElement>();
                ignoredLayout = feedLayout.ignoreLayout;
                feedLayout.ignoreLayout = true;
                group.childAlignment = TextAnchor.UpperRight;
                text.alignment = TextAlignmentOptions.TopRight;
                panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, 1);
                if (sourceBackground)
                {
                    var background = new GameObject("Kill feed background", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                    background.GetComponent<LayoutElement>().ignoreLayout = true;
                    var rect = (RectTransform)background.transform;
                    rect.SetParent(panel, false);
                    rect.SetAsFirstSibling();
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = Vector2.zero;
                    rect.offsetMax = Vector2.zero;
                    feedBackground = background.GetComponent<Image>();
                    feedBackground.raycastTarget = false;
                    feedBackground.sprite = sourceBackground.sprite;
                    feedBackground.overrideSprite = sourceBackground.overrideSprite;
                    feedBackground.material = sourceBackground.material;
                    feedBackground.type = sourceBackground.type;
                    feedBackground.fillCenter = sourceBackground.fillCenter;
                    var chatLayout = sourceBackground.GetComponent<VerticalLayoutGroup>();
                    if (chatLayout) group.padding = new RectOffset(chatLayout.padding.left, chatLayout.padding.right,
                        chatLayout.padding.top, chatLayout.padding.bottom);
                }
            }
            if (!chatCanvas || !feedPanel) return;
            if (feedBackground && sourceBackground)
            {
                feedBackground.enabled = sourceBackground.isActiveAndEnabled && killQueue != null && killQueue.NbLines > 0;
                feedBackground.color = sourceBackground.color;
                bool hideChat = feedBackground.enabled && radioQueue != null && radioQueue.NbLines == 0 &&
                    !(chat && chat.gameObject.activeSelf);
                if (hideChat && !hidChatBacking)
                {
                    chatAlpha = sourceBackground.canvasRenderer.GetAlpha();
                    sourceBackground.canvasRenderer.SetAlpha(0);
                    hidChatBacking = true;
                }
                else if (!hideChat && hidChatBacking) RestoreChatBacking();
                float width = Mathf.Min(sourceBackground.rectTransform.rect.width, chatCanvas.rect.width);
                if (width > 0 && !Mathf.Approximately(width, feedPanel.rect.width))
                    feedPanel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            }
            if (hidden) hiddenFeed.Hide(feedPanel.gameObject);
            else hiddenFeed.Restore();
            var corner = new Vector2(chatCanvas.rect.xMax, chatCanvas.rect.yMax);
            feedPanel.position = chatCanvas.TransformPoint(corner);
        }

        internal void RestoreFeed()
        {
            hiddenFeed.Restore();
            RestoreChatBacking();
            if (feedBackground) UnityEngine.Object.Destroy(feedBackground.gameObject);
            if (feedText) feedText.alignment = textAlignment;
            if (feedGroup) { feedGroup.childAlignment = childAlignment; feedGroup.padding = originalPadding; }
            if (feedPanel)
            {
                feedPanel.anchorMin = anchorsMin; feedPanel.anchorMax = anchorsMax;
                feedPanel.pivot = pivot; feedPanel.sizeDelta = size; feedPanel.anchoredPosition = position;
            }
            if (feedLayout)
            {
                feedLayout.ignoreLayout = ignoredLayout;
                if (createdLayout) UnityEngine.Object.Destroy(feedLayout);
            }
            feedText = null; feedPanel = null; feedLayout = null; feedGroup = null; chatCanvas = null;
            feedBackground = null; sourceBackground = null;
            killQueue = null; radioQueue = null; chat = null;
        }

        private void RestoreChatBacking()
        {
            if (hidChatBacking && sourceBackground) sourceBackground.canvasRenderer.SetAlpha(chatAlpha);
            hidChatBacking = false;
        }

        internal void Hide(bool wake)
        {
            var canvas = FlightHud.i ? FlightCanvas.GetValue(FlightHud.i) as Canvas : null;
            flight.Hide(canvas ? canvas.gameObject : null, wake, CombatHUD.i);
            if (DynamicMap.i && !DynamicMap.mapMaximized) map.Hide(DynamicMap.i.gameObject);
            else map.Restore();
        }


        internal void Restore() { PhysicalLayer.Restore(); flight.Restore(); map.Restore(); }
    }

    internal sealed class CockpitModel
    {
        private Renderer[] parts;
        private bool[] prior;
        private Camera cockpitCamera;
        private bool cameraEnabled;

        internal void Hide(Aircraft plane, Camera camera)
        {
            if (parts != null) return;
            var renderers = new HashSet<Renderer>(plane.GetComponentsInChildren<Renderer>(true));
            foreach (var part in plane.partLookup)
                if (part && !part.IsDetached()) renderers.UnionWith(part.GetComponentsInChildren<Renderer>(true));
            parts = new Renderer[renderers.Count]; renderers.CopyTo(parts);
            prior = new bool[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                prior[i] = parts[i].forceRenderingOff;
                parts[i].forceRenderingOff = true;
            }
            cockpitCamera = camera;
            if (camera) { cameraEnabled = camera.enabled; camera.enabled = false; }
        }

        internal void Restore()
        {
            if (parts == null) return;
            for (int i = 0; i < parts.Length; i++) if (parts[i]) parts[i].forceRenderingOff = prior[i];
            if (cockpitCamera) cockpitCamera.enabled = cameraEnabled;
            parts = null; prior = null; cockpitCamera = null;
        }
    }

    internal static class WeaponCues
    {
        internal static bool UsesRocketSight(WeaponStation station)
        {
            var info=station!=null ? station.WeaponInfo : null;
            return info && info.laserGuided && !info.bomb && !info.glideBomb;
        }

        // Read the game's decision for the roster without editing the sight or its label.
        internal static bool RocketReady(Aircraft plane,WeaponStation station,Unit unit)
        {
            if (!UsesRocketSight(station) || !plane || !plane.weaponManager || MissileAircraft!=plane ||
                MissileStation!=station || MissileFrame!=Time.frameCount || GroupEnvelope || !LaunchEnvelope ||
                !unit || unit.disabled || EvaluatedTarget!=unit || Hint!="SHOOT") return false;
            var targets=plane.weaponManager.GetTargetList();
            return targets!=null && targets.Count>0 && targets[0]==unit;
        }

        internal static void NoteRocket(Aircraft aircraft,WeaponStation station,List<Unit> list,
            bool hidden,bool ready,TMP_Text hint,bool refreshed)
        {
            // The sight moves every frame. The game updates its text at 10 Hz.
            // Between updates only the previously evaluated contact owns that text.
            var target=list!=null && list.Count>0 ? list[0]:null;
            bool same=MissileAircraft==aircraft && MissileStation==station && !GroupEnvelope &&
                EvaluatedTarget==target && Time.frameCount-MissileFrame<=1;
            Note(aircraft,station,list,target,false,hidden || (!refreshed && !same),ready,hint);
        }

        internal static void Note(Aircraft aircraft, WeaponStation station, List<Unit> list, Unit target,
            bool group, bool hidden, bool ready, TMP_Text hint)
        {
            if(!aircraft || !GameManager.IsLocalAircraft(aircraft)) return;
            MissileAircraft=aircraft;
            MissileStation=station;
            MissileFrame=Time.frameCount;
            bool valid=!hidden && target && list!=null && list.Contains(target);
            EvaluatedTarget=valid?target:null;
            GroupEnvelope=valid && group;
            LaunchEnvelope=valid && ready;
            Hint=valid && hint && hint.isActiveAndEnabled ? hint.text : null;
        }
        internal static Aircraft MissileAircraft;
        internal static WeaponStation MissileStation;
        internal static int MissileFrame = -5;
        internal static bool LaunchEnvelope, GroupEnvelope;
        internal static string Hint;
        internal static Unit EvaluatedTarget;
    }

    [HarmonyPatch(typeof(HUDMissileState), "UpdateWeaponDisplay")]
    internal static class ReadMissileState
    {
        private static void Postfix(Aircraft __0, List<Unit> __1, WeaponStation ___weaponStation,
            bool ___hidden, bool ___allRequirementsMet, TextMeshProUGUI ___hint, Unit ___farTarget)
        {
            WeaponCues.Note(__0,___weaponStation,__1,___farTarget,true,___hidden,___allRequirementsMet,___hint);
        }
    }

    [HarmonyPatch(typeof(HUDLaserGuidedState), "UpdateWeaponDisplay")]
    internal static class ReadLaserState
    {
        private static void Prefix(float ___lastTextDisplay,out float __state){__state=___lastTextDisplay;}
        private static void Postfix(Aircraft __0, List<Unit> __1, WeaponStation ___weaponStation,
            bool ___hidden, bool ___allRequirementsMet, TextMeshProUGUI ___hint,float ___lastTextDisplay,float __state)
        {
            WeaponCues.NoteRocket(__0,___weaponStation,__1,___hidden,___allRequirementsMet,___hint,
                ___lastTextDisplay!=__state);
        }
    }

    [HarmonyPatch(typeof(CameraCockpitState), "UpdateState")]
    internal static class CockpitUpdate
    {
        internal static IEnumerable<CodeInstruction> ReplaceView(IEnumerable<CodeInstruction> code, string field, string replacement)
        {
            FieldInfo expected = AccessTools.Field(typeof(CameraStateManager), field);
            int matched = 0;
            foreach (var instruction in code)
            {
                if (instruction.LoadsField(expected))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(CockpitUpdate), replacement);
                    ++matched;
                }
                yield return instruction;
            }
            if (matched != 1) throw new MissingFieldException("Native switch-view path changed: " + field);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var euler = AccessTools.Method(typeof(Quaternion), "Euler", new[]{typeof(float),typeof(float),typeof(float)});
            var look = AccessTools.Method(typeof(CockpitUpdate), "LookRotation");
            int matches = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(euler)) { instruction.operand = look; ++matches; }
                yield return instruction;
            }
            if (matches != 1) throw new MissingMethodException("Native cockpit look rotation changed.");
        }

        private static Quaternion LookRotation(float pitch, float yaw, float roll)
        {
            return FlightviewPlugin.Instance.CockpitLookRotation(pitch, yaw, roll);
        }

        private static CameraBaseState FirstExternal(CameraStateManager cam)
        {
            return FlightviewPlugin.Instance.UseCamera(cam) ? FlightviewPlugin.Instance.NextFlightView(cam) : cam.orbitState;
        }

        internal static CameraBaseState AfterExternal(CameraStateManager cam)
        {
            return FlightviewPlugin.Instance.UseCamera(cam) ? FlightviewPlugin.Instance.NextFlightView(cam) : cam.TVState;
        }

        internal static CameraBaseState AfterOrbit(CameraStateManager cam)
        {
            return FlightviewPlugin.Instance.ViewBeforeOrbit(cam) ?? cam.TVState;
        }

        private static void Prefix() { FlightviewPlugin.Instance.Restore(); }
        private static void Postfix(CameraStateManager __0) { FlightviewPlugin.Instance.AfterCockpit(__0); }
    }

    [HarmonyPatch(typeof(CameraCockpitState), "LeaveState")]
    internal static class CockpitLeave
    {
        private static void Prefix() { FlightviewPlugin.Instance.ExitView(); }
    }

    [HarmonyPatch(typeof(CameraOrbitState), "ChangeState")]
    internal static class OrbitChange
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            return CockpitUpdate.ReplaceView(code, "TVState", "AfterOrbit");
        }
    }

    [HarmonyPatch(typeof(CameraOrbitState), "LeaveState")]
    internal static class OrbitLeave
    {
        private static void Prefix() { FlightviewPlugin.Instance.LeaveOrbit(); }
    }

}
