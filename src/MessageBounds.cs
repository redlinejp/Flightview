using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class NativeHud
    {
        private static readonly FieldInfo RadioText = AccessTools.Field(typeof(MessageUI),"messageText");
        private readonly Vector3[] messageCorners=new Vector3[4];
        private MessageUI boundMessages;
        private TextMeshProUGUI messageLines,killLines;
        private Image chatBacking;
        private ChatBox inputBox;

        // Read the laid-out rectangles on repaint. A feed entry can occupy many
        // lines, the UI scale can change and the kill feed can switch corners.
        // No guessed line counts, input capture or changes to the native layout.
        internal void MessageBounds(List<Rect> result, KillFeedLocation location)
        {
            result.Clear();
            var ui=MessageUI.i;
            if(!ui || !ui.isActiveAndEnabled)return;
            if(ui!=boundMessages){
                boundMessages=ui;
                messageLines=RadioText.GetValue(ui) as TextMeshProUGUI;
                killLines=KillText.GetValue(ui) as TextMeshProUGUI;
                chatBacking=Background.GetValue(ui) as Image;
                inputBox=ChatBoxField.GetValue(ui) as ChatBox;
            }
            if(IsDrawn(chatBacking))CaptureRect(result,chatBacking.rectTransform,chatBacking.canvas);
            if(IsDrawn(messageLines) && !string.IsNullOrWhiteSpace(messageLines.text))
                CaptureRect(result,messageLines.rectTransform,messageLines.canvas);
            if(inputBox && inputBox.gameObject.activeInHierarchy)
                CaptureRect(result,inputBox.transform as RectTransform,inputBox.GetComponentInParent<Canvas>());
            if(location==KillFeedLocation.Hidden)return;
            if(location==KillFeedLocation.UpperRight && IsDrawn(feedBackground))
                CaptureRect(result,feedPanel,feedBackground.canvas);
            if(IsDrawn(killLines) && !string.IsNullOrWhiteSpace(killLines.text))
                CaptureRect(result,killLines.rectTransform,killLines.canvas);
        }

        private static bool IsDrawn(Graphic graphic)
        {
            return graphic && graphic.isActiveAndEnabled && graphic.color.a>.001f &&
                graphic.canvasRenderer.GetInheritedAlpha()>.001f && graphic.canvasRenderer.GetAlpha()>.001f;
        }

        private void CaptureRect(List<Rect> result,RectTransform frame,Canvas canvas)
        {
            if(!frame || !canvas || !canvas.isActiveAndEnabled)return;
            var root=canvas.rootCanvas;
            var camera=root.renderMode==RenderMode.ScreenSpaceOverlay?null:root.worldCamera;
            frame.GetWorldCorners(messageCorners);
            float left=Screen.width,top=Screen.height,right=0,bottom=0;
            for(int i=0;i<4;i++){
                Vector2 pt=RectTransformUtility.WorldToScreenPoint(camera,messageCorners[i]);
                left=Mathf.Min(left,pt.x);
                right=Mathf.Max(right,pt.x);
                top=Mathf.Min(top,Screen.height-pt.y);
                bottom=Mathf.Max(bottom,Screen.height-pt.y);
            }
            if(right>left && bottom>top)result.Add(Rect.MinMaxRect(left,top,right,bottom));
        }
    }
}
