using BepInEx.Configuration;
using UnityEngine;

namespace Flightview
{
    internal enum Command
    {
        View, Cockpit, Orbit, Radar, Select, Follow, Track, Look, Multi, Count
    }

    internal sealed partial class FlightShortcuts
    {
        internal const int Count=(int)Command.Count;
        internal static readonly string[] Titles={
            "Cycle view","Show / hide cockpit","Enter / leave orbit","Cycle radar and maps","Select next target",
            "Follow temporarily","Toggle target view","Look at target","Toggle multi-lock"
        };
        internal static readonly string[] Also={
            "Tap Switch View","First person only","Hold Switch View","Hold Switch Countermeasure","Tap Select",
            "Hold Select","Center in chase","Hold in chase","Hold Next Weapon"
        };
        // Retain the original setting names and keyboard chords on upgrade.
        private static readonly string[] Names={
            "Switch chase","Toggle cockpit model","Toggle orbit","Cycle radar","Cycle target",
            "Follow temporarily","Chase tracking","Look at target","Toggle multi-lock"
        };
        internal static KeyboardShortcut Default(int i)
        {
            switch((Command)i)
            {
                case Command.Cockpit:return new KeyboardShortcut(KeyCode.F6,KeyCode.LeftControl);
                case Command.Radar:return new KeyboardShortcut(KeyCode.F7,KeyCode.LeftControl);
                case Command.View:return new KeyboardShortcut(KeyCode.F8,KeyCode.LeftControl);
                case Command.Select:return new KeyboardShortcut(KeyCode.F9,KeyCode.LeftControl);
                case Command.Look:return new KeyboardShortcut(KeyCode.LeftAlt);
                default:return KeyboardShortcut.Empty;
            }
        }

        internal const string Module="Flightview";
        private static bool Continuous(int i){return i==(int)Command.Look || i==(int)Command.Follow;}
    }
}
