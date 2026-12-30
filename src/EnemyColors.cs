using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    public sealed partial class FlightviewPlugin
    {
        internal FlightHudOverlay ColorDisplay
        {
            get { return isActiveAndEnabled && OwnsHud && ScopeOptions!=null &&
                ScopeOptions.Current.AlternateEnemyColors ? hud : null; }
        }
    }

    internal sealed partial class FlightHudOverlay
    {
        internal bool ReadMarkerLocks()
        {
            if(!Visible || !worldAircraft || !worldCamera || !worldCamera.enabled)return false;
            SampleFireControl(worldAircraft);
            ReadAssignments(worldAircraft,false);
            return true;
        }

        internal bool MarkerLocked(Unit unit) { return confirmed.Contains(unit); }
        internal Color ContactTint(Unit unit,Color normal,Color selected,Color locked)
        {
            // The native selected flag can be filtered during acquisition.
            // The per-aircraft designation order still identifies that contact.
            return MarkerLocked(unit)?locked:designated.Contains(unit)?selected:normal;
        }

        internal bool Incoming(Unit unit)
        {
            var missile=unit as Missile;
            if(!missile)return false;
            var warning=worldAircraft.GetMissileWarningSystem();
            return warning && warning.knownMissiles!=null && warning.knownMissiles.Contains(missile);
        }
    }

    // Only touch the HUD's contact tint. The map, seeker, warning system,
    // selection state and marker geometry still belong to the game.
    internal static class EnemyColors
    {
        private static FlightHudOverlay overlay;
        private static int glassFrame=-1, legacyFrame=-1;
        internal static readonly Color Amber=new Color(1f,.69f,.10f);
        private static Color normal,selected,locked;
        private static List<HUDUnitMarker> markers;
        internal static List<HUDUnitMarker> CanvasMarkers {get{return legacyFrame==Time.frameCount?markers:null;}}
        private struct Tint
        {
            internal Color Before,Paint;
            internal int Frame;
        }

        // Legacy markers cache their color across frames. Avoid invalidating
        // unchanged UI meshes and restore only colors still owned by this pass.
        private static readonly Dictionary<Image,Tint> tinted=new Dictionary<Image,Tint>();
        private static readonly List<Image> expired=new List<Image>();

        internal static void Restore()
        {
            glassFrame=legacyFrame=-1;
            overlay=null;
            markers=null;
            RestoreCanvas(-1);
        }

        private static void RestoreCanvas(int keep)
        {
            foreach(var pair in tinted){
                if(keep>=0 && pair.Value.Frame==keep)continue;
                var image=pair.Key;
                if(image && image.color.Equals(pair.Value.Paint))image.color=pair.Value.Before;
                expired.Add(image);
            }
            foreach(var image in expired)tinted.Remove(image);
            expired.Clear();
        }

        internal static void StartGlass()
        {
            glassFrame=-1;
            overlay=null;
            var mod=FlightviewPlugin.Instance;
            if(!mod || !PhysicalLayer.PhysicalMode)return;
            var display=mod.ColorDisplay;
            if(display==null || !display.ReadMarkerLocks())return;
            // The native renderer feeds linear colors into its marker job,
            // which subsequently applies spotting, distance and warning fades.
            normal=HudTheme.Ink.linear;
            selected=Amber.linear;
            locked=HudTheme.Alert.linear;
            glassFrame=Time.frameCount;
            overlay=display;
        }

        internal static void Glass(Unit unit,FactionMode relationship,ref PhysicalHUDMarkerManager.MarkerInput marker)
        {
            if(relationship!=FactionMode.Enemy || glassFrame!=Time.frameCount || overlay==null ||
               !unit || unit.disabled || overlay.Incoming(unit))return;
            var tint=overlay.ContactTint(unit,normal,selected,locked);
            tint.a=marker.color.w;
            marker.color=tint;
        }

        internal static void StartCanvas(List<HUDUnitMarker> visible)
        {
            markers=visible;
            legacyFrame=Time.frameCount;
            if(visible==null)RestoreCanvas(-1);
        }

        internal static void PaintCanvas(FlightHudOverlay display)
        {
            int frame=Time.frameCount;
            var mod=FlightviewPlugin.Instance;
            if(markers==null || legacyFrame!=frame || PhysicalLayer.PhysicalMode ||
               !mod || mod.ColorDisplay!=display || !display.ReadMarkerLocks()){
                RestoreCanvas(-1);
                return;
            }
            Color green=HudTheme.Ink,red=HudTheme.Alert;
            var theme=HudTheme.Colors;
            foreach(var marker in markers){
                if(marker==null || !marker.image || !marker.image.enabled || !marker.unit ||
                   marker.unit.disabled || DynamicMap.GetFactionMode(marker.unit.NetworkHQ)!=FactionMode.Enemy ||
                   display.Incoming(marker.unit))continue;
                var image=marker.image;
                var current=image.color;
                Tint old;
                if(!tinted.TryGetValue(image,out old) || !current.Equals(old.Paint))old.Before=current;
                var color=display.ContactTint(marker.unit,green,Amber,red);
                // Legacy adds a warning component to the base hue when a unit
                // is first seen or flashing. Keep that modulation and opacity.
                if(!marker.selected && theme)color+=old.Before-theme.HudUnitHostile;
                color.a=old.Before.a;
                if(!current.Equals(color))image.color=color;
                old.Paint=color;
                old.Frame=frame;
                tinted[image]=old;
            }
            RestoreCanvas(frame);
        }
    }

    [HarmonyPatch(typeof(PhysicalHUDMarkerManager),"LateUpdate")]
    internal static class PrepareEnemyColors
    {
        private static void Prefix(){EnemyColors.StartGlass();}
    }

    [HarmonyPatch(typeof(PhysicalHUDMarkerManager),"SetupMarkerForUnit")]
    internal static class ColorGlassContact
    {
        // Runs on the final marker, after any companion's selection filter.
        private static void Postfix(Unit __1,FactionMode __6,ref PhysicalHUDMarkerManager.MarkerInput __result)
        {
            EnemyColors.Glass(__1,__6,ref __result);
        }
    }

    [HarmonyPatch(typeof(CombatHUD),"UpdateMarkers")]
    internal static class ReadCanvasContacts
    {
        private static void Postfix(CombatHUD __instance,List<HUDUnitMarker> ___markers)
        {
            EnemyColors.StartCanvas(__instance.drawUnitMarkers?___markers:null);
        }
    }
}
