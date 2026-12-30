using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        // Only the owner of a full-screen shot can request this frame. A frame
        // stamp expires by itself if the camera stops or a callback is missed.
        private int suppressedFrame=-1;
        private bool HudSuppressed { get { return suppressedFrame==Time.frameCount; } }

        public IDictionary<string,Delegate> GetTracerHudV1()
        {
            return new Dictionary<string,Delegate>{
                {"GridEnabled",new Func<bool>(()=>data.Layout.TraceEnabled)},
                {"Frame",new Func<Rect,Rect>(data.Layout.VideoFrame)},
                {"HideHud",new Action(HideForCamera)}
            };
        }

        private void HideForCamera()
        {
            if(!this || !isActiveAndEnabled || hud==null)return;
            suppressedFrame=Time.frameCount;
            // The overlay, direction cue and aircraft display use separate
            // rendering paths. Keep native instruments under their usual owner.
            hud.SetWorldView(null,null);
            hud.StoreDisplay.Hide();
        }
    }
}
