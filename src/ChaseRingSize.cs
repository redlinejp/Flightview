using System.Reflection;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        private readonly ChaseRingSize chaseRings = new ChaseRingSize();

        internal void FitChaseRings(Aircraft plane, Camera lens)
        {
            if (!applied || plane != aircraft || !RearHud || owner.mainCamera != lens ||
                !plane.weaponManager || !CombatHUD.i || CombatHUD.i.aircraft != plane) return;
            var station = plane.weaponManager.currentWeaponStation;
            if (station == null || !station.WeaponInfo || !station.WeaponInfo.laserGuided) return;
            chaseRings.Fit(CombatHUD.i, lens.fieldOfView, nativeFov);
        }
    }

    // Only the rendered diameters change. The game still supplies the ring
    // meshes, aim, range, angular limits, colors and visibility.
    internal sealed class ChaseRingSize
    {
        private static readonly FieldInfo State = AccessTools.Field(typeof(CombatHUD), "weaponState");
        private static readonly FieldInfo GlassOuter = AccessTools.Field(typeof(PhysicalHUDLaserGuidedState), "outerCircle");
        private static readonly FieldInfo GlassInner = AccessTools.Field(typeof(PhysicalHUDLaserGuidedState), "innerCircle");
        private static readonly FieldInfo FlatOuter = AccessTools.Field(typeof(HUDLaserGuidedState), "outerCircle");
        private static readonly FieldInfo FlatFov = AccessTools.Field(typeof(HUDLaserGuidedState), "fovPrev");

        private struct Scale
        {
            private Transform ring;
            private Vector3 original, displayed;

            internal void Apply(Component graphic, float factor)
            {
                if (!graphic || !graphic.gameObject.activeInHierarchy) return;
                ring = graphic.transform;
                original = ring.localScale;
                displayed = original * factor;
                ring.localScale = displayed;
            }

            internal void Restore()
            {
                // A station or view change can replace the scale after drawing.
                if (ring && ring.localScale.Equals(displayed)) ring.localScale = original;
                ring = null;
            }
        }

        private Scale outer, inner;

        internal void Restore()
        {
            outer.Restore();
            inner.Restore();
        }

        internal static float Factor(float drawn, float stock, bool physical)
        {
            if (!(drawn > 0f && drawn < 180f && stock > 0f && stock < 180f)) return 1f;
            // Canvas uses inverse FOV. Projected 3D geometry uses the
            // reciprocal tangent of the vertical half-angle instead.
            return physical ? Mathf.Tan(drawn * Mathf.Deg2Rad * .5f) / Mathf.Tan(stock * Mathf.Deg2Rad * .5f)
                            : drawn / stock;
        }

        internal void Fit(CombatHUD hud, float drawn, float stock)
        {
            Restore();
            if (State == null) return;
            var sight = State.GetValue(hud) as HUDWeaponState;
            if (!sight) return;
            if (sight is PhysicalHUDLaserGuidedState && GlassOuter != null && GlassInner != null)
            {
                float factor = Factor(drawn, stock, true);
                outer.Apply(GlassOuter.GetValue(sight) as Component, factor);
                inner.Apply(GlassInner.GetValue(sight) as Component, factor);
            }
            else if (sight is HUDLaserGuidedState && FlatOuter != null && FlatFov != null)
            {
                // The 2D inner cue has a fixed size. Only its outer ring
                // depends on the field of view cached by the native HUD.
                float factor = Factor((float)FlatFov.GetValue(sight), stock, false);
                outer.Apply(FlatOuter.GetValue(sight) as Component, factor);
            }
        }
    }
}
