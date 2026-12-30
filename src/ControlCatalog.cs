using BepInEx.Configuration;
using UnityEngine;

namespace Flightview
{
    internal enum Command
    {
        View, Cockpit, Orbit, Radar, Track, Look, Count
    }

    internal sealed partial class FlightShortcuts
    {
        internal const int Count=(int)Command.Count;
        internal static readonly string[] Titles={
            "Cycle view","Show / hide cockpit","Enter / leave orbit","Cycle radar and maps",
            "Track target (toggle)","Track target (hold)"
        };
        internal static readonly string[] Also={
            "Tap Switch View","First person only","Hold Switch View","Hold Switch Countermeasure",
            "Center in chase","Hold in chase"
        };
        // Retain the original setting names and keyboard chords on upgrade.
        private static readonly string[] Names={
            "Switch chase","Toggle cockpit model","Toggle orbit","Cycle radar",
            "Chase tracking","Look at target"
        };
        internal static KeyboardShortcut Default(int i)
        {
            switch((Command)i)
            {
                case Command.Cockpit:return new KeyboardShortcut(KeyCode.F6,KeyCode.LeftControl);
                case Command.Radar:return new KeyboardShortcut(KeyCode.F7,KeyCode.LeftControl);
                case Command.View:return new KeyboardShortcut(KeyCode.F8,KeyCode.LeftControl);
                case Command.Look:return new KeyboardShortcut(KeyCode.LeftAlt);
                default:return KeyboardShortcut.Empty;
            }
        }

        internal const string Module="Flightview";
        private static bool Continuous(int i){return i==(int)Command.Look;}
    }
}
