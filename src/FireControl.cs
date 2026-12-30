using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private static bool UsesSeeker(WeaponInfo info)
        {
            return info && (info.missile || info.glideBomb || info.laserGuided || info.name == "info_missile_ufo");
        }

        private static bool CurrentMissile(Aircraft plane, WeaponStation station)
        {
            return station != null && UsesSeeker(station.WeaponInfo) && WeaponCues.MissileStation == station &&
                WeaponCues.MissileAircraft == plane && Time.frameCount - WeaponCues.MissileFrame <= 1;
        }

        private readonly List<Unit> readyRows = new List<Unit>();

        // The physical marker job collects colors before the canvas pass.
        // Sample the native weapon state only once, whichever display runs first.
        private void SampleFireControl(Aircraft plane)
        {
            if(worldFrame==Time.frameCount)return;
            worldFrame=Time.frameCount;
            UpdateFireControl(plane);
        }

        private void UpdateFireControl(Aircraft plane)
        {
            // Flightview reads the native cues for contact colors. Only the
            // optional multi-lock provider contributes a count to the stores panel.
            UpdateContactPositions(plane);
            BeginCursors(plane);
            readyRows.Clear();
            var mode=FlightviewPlugin.Instance.Targeting;
            if (cursorStation!=null && mode.Multi && mode.Owns(plane,cursorStation) &&
                !mode.NativeMapActive && !cursorStation.SalvoInProgress)
                mode.Status(readyRows);
            RefreshSelectedCount(cursorStation);
        }
    }
}
