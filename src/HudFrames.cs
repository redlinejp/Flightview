using UnityEngine;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        private void SetHud(Aircraft plane, bool enabled, bool cockpit)
        {
            // Native side panels already draw while the center display is
            // starting. Replace them on the first playable frame. The cockpit
            // screens and the input lockout still follow the game's boot.
            hud.Visible = enabled && !FlightviewOptions.Active && GameManager.flightControlsEnabled && !DynamicMap.mapMaximized &&
                Time.timeScale > 0 && !(CameraControlUI.i && CameraControlUI.i.isOpen);
            hud.Cockpit = cockpit;
            hud.ShowForwardCue = cockpit && hudOnly;
            if(HudSuppressed && hud.Visible){
                nativeLayers.Hide(!cockpit);
                HideForCamera();
                return;
            }
            hud.SetWorldView(hud.Visible ? plane : null, hud.Visible ? owner.mainCamera : null);
            if (!hud.Visible) { hud.StoreDisplay.Hide(); nativeLayers.Restore(); return; }
            nativeLayers.Hide(!cockpit);
            hud.Refresh(plane, showDamageReadout.Value);
            hud.StoreDisplay.Update(plane, owner.mainCamera);
        }


        internal bool OwnsHud
        {
            get
            {
                return isActiveAndEnabled && hud != null && hud.Visible && !FlightviewOptions.Active && owner && owner == CameraStateManager.i &&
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
            if (Event.current.type != EventType.Repaint) return;
            NativeHud.ReleaseUnusedGroups();
            if (OwnsHud && !HudSuppressed)
            {
                hud.InsetVisible=Trace.Paint() || (data.Layout.TraceEnabled && Trace.ExternalFrame);
                if(data.Layout.Targets==TargetPlacement.Follow)
                    nativeLayers.MessageBounds(hud.FeedPixels,killFeed.Value);
                hud.Draw(aircraft, owner.mainCamera, showTopLeft.Value);
                hud.DrawLockFeedback(aircraft);
            }
        }

        private void LateUpdate()
        {
            if(!OwnsHud)EnemyColors.Restore();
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
}
