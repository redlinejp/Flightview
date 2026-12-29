using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using System.Linq;
using Rewired;
using UnityEngine;

namespace Flightview
{
    internal enum Command
    {
        View, Cockpit, Orbit, Radar, Select, Follow, Track, Look, Multi, Count
    }

    internal struct Shortcut
    {
        internal KeyboardShortcut Keyboard;
        internal ControllerButton Button;
        internal bool Same(Shortcut other)
        {
            return Keyboard.Equals(other.Keyboard) &&
                (Button==other.Button || Button!=null && other.Button!=null && Button.Save()==other.Button.Save());
        }
    }

    internal sealed class FlightShortcuts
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
        private readonly ConfigFile file;
        internal Func<KeyboardShortcut,bool> Reserved {get;set;}
        private readonly ConfigEntry<KeyboardShortcut>[] keys=new ConfigEntry<KeyboardShortcut>[Count];
        private readonly ConfigEntry<string>[] buttons=new ConfigEntry<string>[Count];
        private readonly ControllerButton[] devices=new ControllerButton[Count];
        private readonly Chord[] chords=new Chord[Count];
        internal static readonly KeyCode[] Modifiers={KeyCode.LeftControl,KeyCode.RightControl,KeyCode.LeftShift,
            KeyCode.RightShift,KeyCode.LeftAlt,KeyCode.RightAlt,KeyCode.LeftCommand,KeyCode.RightCommand};

        // BepInEx's menu shortcut test also rejects held flight keys and stick
        // buttons. Match the chord's modifiers precisely, leaving unrelated
        // steering and fire inputs alone. Cache the key list outside Update.
        private struct Chord
        {
            private readonly KeyCode main;
            private readonly KeyCode[] additional;
            private readonly int required;
            internal Chord(KeyboardShortcut key)
            {
                main=key.MainKey;
                additional=key.Modifiers.ToArray();
                required=0;
                for(int i=0;i<Modifiers.Length;i++)
                    if(main==Modifiers[i] || Array.IndexOf(additional,Modifiers[i])>=0)required|=1<<i;
            }
            internal bool Active(IInputSystem input,bool held)
            {
                if(main==KeyCode.None || !(held?input.GetKey(main):input.GetKeyDown(main)))return false;
                for(int i=0;i<additional.Length;i++)if(!input.GetKey(additional[i]))return false;
                if(held)return true;
                for(int i=0;i<Modifiers.Length;i++)
                    if((required & (1<<i))==0 && input.GetKey(Modifiers[i]))return false;
                return true;
            }
        }
        private readonly bool[] down=new bool[Count],held=new bool[Count];
        private int lastSample=-1;
        private bool suspended;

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

        internal FlightShortcuts(ConfigFile config)
        {
            file=config;
            bool auto=file.SaveOnConfigSet;
            file.SaveOnConfigSet=false;
            try{
                for(int i=0;i<Count;i++){
                    keys[i]=file.Bind("Controls",Names[i],Default(i),Titles[i]+". Set in Options > Flightview > Controls.");
                    buttons[i]=file.Bind("Controller buttons",Names[i],"","Assign a joystick or gamepad button in Flightview controls.");
                    int slot=i;
                    chords[slot]=new Chord(keys[slot].Value);
                    keys[slot].SettingChanged+=delegate{chords[slot]=new Chord(keys[slot].Value);};
                    devices[slot]=ControllerButton.Read(buttons[slot].Value);
                    buttons[slot].SettingChanged+=delegate{devices[slot]=ControllerButton.Read(buttons[slot].Value);};
                }
            }
            finally{file.SaveOnConfigSet=auto;}
        }
        internal Shortcut[] Snapshot()
        {
            var snapshot=new Shortcut[Count];
            for(int i=0;i<Count;i++)snapshot[i]=new Shortcut{Keyboard=keys[i].Value,Button=devices[i]};
            return snapshot;
        }
        private void Apply(Shortcut[] changes)
        {
            for(int i=0;i<Count;i++){
                keys[i].Value=changes[i].Keyboard;
                buttons[i].Value=changes[i].Button==null?"":changes[i].Button.Save();
            }
        }
        internal void Save(Shortcut[] changes)
        {
            if(changes==null || changes.Length!=Count)throw new ArgumentException("Incomplete shortcut list");
            var before=Snapshot();
            bool auto=file.SaveOnConfigSet;
            file.SaveOnConfigSet=false;
            try{Apply(changes);file.Save();}
            catch{Apply(before);throw;}
            finally{file.SaveOnConfigSet=auto;}
        }

        // One logical press per frame even if both alternatives were pressed.
        // Do not treat an already held button as a press on resume or reconnect.
        internal void Sample(bool active,int frame)
        {
            if(!active){
                Array.Clear(down,0,Count); Array.Clear(held,0,Count);
                suspended=true; lastSample=frame; return;
            }
            if(lastSample==frame)return;
            lastSample=frame;
            var player=GameManager.playerInput;
            var input=UnityInput.Current;
            IList<Joystick> sticks=ReInput.isReady && player!=null ? player.controllers.Joysticks:null;
            for(int i=0;i<Count;i++){
                var key=chords[i];
                var device=devices[i];
                Joystick stick=device==null?null:device.Match(sticks);
                bool press=key.Active(input,false) ||
                    (stick!=null && stick.GetButtonDownById(device.Element));
                bool continuous=i==(int)Command.Look || i==(int)Command.Follow;
                down[i]=!suspended && press;
                if(continuous){
                    bool level=key.Active(input,true) ||
                        (stick!=null && stick.GetButtonById(device.Element));
                    held[i]=level && (held[i] || down[i]);
                }
            }
            suspended=false;
        }
        internal bool Pressed(Command command){return down[(int)command];}
        internal bool Held(Command command){return held[(int)command];}
    }
}
