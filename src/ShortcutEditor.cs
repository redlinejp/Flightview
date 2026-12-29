using System;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using Rewired;
using UnityEngine;

namespace Flightview
{
    // A page-local draft. Neither capture nor Revert writes into a controller map.
    internal sealed class ShortcutEditor
    {
        private static KeyCode[] Modifiers{get{return FlightShortcuts.Modifiers;}}
        private readonly FlightShortcuts live;
        private Shortcut[] saved;
        internal Shortcut[] Items {get;private set;}
        internal string Status {get;private set;}
        internal bool Warning {get;private set;}
        internal int Listening {get;private set;}
        internal bool Stick {get;private set;}
        private int started;
        private float deadline;
        private KeyCode pending;
        internal bool Dirty
        {
            get{
                for(int i=0;i<Items.Length;i++)if(!Items[i].Same(saved[i]))return true;
                return false;
            }
        }
        internal ShortcutEditor(FlightShortcuts source)
        {
            live=source;
            Revert();
        }
        private void End(string text,bool issue=false)
        {
            Listening=-1;
            Status=text;
            Warning=issue;
            pending=KeyCode.None;
        }
        internal void Revert()
        {
            Items=live.Snapshot();
            saved=(Shortcut[])Items.Clone();
            End("Choose a slot, then press a key, mouse button or controller button.");
        }
        internal void Defaults()
        {
            for(int i=0;i<Items.Length;i++)Items[i]=new Shortcut{Keyboard=FlightShortcuts.Default(i)};
            End("Flightview defaults selected. Save to apply them.");
        }
        internal void Save()
        {
            if(Listening>=0 || !Dirty)return;
            // The other page can save its own draft while these changes are pending.
            for(int i=0;i<Items.Length;i++)
                if(!SameChord(saved[i].Keyboard,Items[i].Keyboard) && Reserved(i,Items[i].Keyboard))return;
            live.Save(Items);
            saved=(Shortcut[])Items.Clone();
            End("Controls saved. The game’s own bindings are unchanged.");
        }
        internal void Clear(int index,bool stick)
        {
            if(stick)Items[index].Button=null;
            else Items[index].Keyboard=KeyboardShortcut.Empty;
            End("Cleared "+FlightShortcuts.Titles[index]+". Save to apply.");
        }
        internal void Cancel(){End("Capture cancelled. Your previous binding is intact.");}

        internal void Begin(int index,bool stick,int frame,float time)
        {
            Listening=index; Stick=stick; pending=KeyCode.None;
            Warning=false; started=frame; deadline=time+12;
            Status=(stick?"Press a gamepad or joystick button.":"Press a key or mouse button. Release a modifier to use it alone.")+
                "   Esc cancels. Capture ends after 12 seconds.";
        }
        internal static string Caption(KeyboardShortcut key)
        {
            if(key.MainKey==KeyCode.None)return "Unbound";
            string name=key.MainKey.ToString();
            if(key.MainKey>=KeyCode.Mouse0 && key.MainKey<=KeyCode.Mouse6)
                name="Mouse "+((int)key.MainKey-(int)KeyCode.Mouse0+1);
            string chord="";
            foreach(var k in key.Modifiers)chord+=ModifierName(k)+" + ";
            return chord+(Modifier(key.MainKey)?ModifierName(key.MainKey):name.Replace("Alpha",""));
        }
        private static string ModifierName(KeyCode k)
        {
            return k.ToString().Replace("Control","Ctrl").Replace("Left","L ").Replace("Right","R ");
        }
        private static bool Modifier(KeyCode k){return Array.IndexOf(Modifiers,k)>=0;}
        private bool ReadKeys(IInputSystem input,out KeyboardShortcut keys)
        {
            keys=KeyboardShortcut.Empty;
            foreach(var k in Modifiers)if(input.GetKeyDown(k))pending=k;
            if(input.anyKeyDown){
                foreach(var k in input.SupportedKeyCodes){
                    if(k==KeyCode.None || k==KeyCode.Escape || (int)k>(int)KeyCode.Mouse6 ||
                        Modifier(k) || !input.GetKeyDown(k))continue;
                    keys=new KeyboardShortcut(k,Modifiers.Where(x=>input.GetKey(x)).ToArray()); return true;
                }
            }
            if(pending==KeyCode.None || !input.GetKeyUp(pending))return false;
            keys=new KeyboardShortcut(pending,Modifiers.Where(x=>x!=pending && input.GetKey(x)).ToArray());
            return true;
        }
        internal void Poll(int frame,float time)
        {
            if(Listening<0 || frame<=started)return;
            var input=UnityInput.Current;
            if(time>=deadline || input.GetKeyDown(KeyCode.Escape)){Cancel();return;}
            string warning=null;
            var candidate=Items[Listening];
            if(Stick)
            {
                if(!ReInput.isReady)return;
                candidate.Button=ControllerButton.Capture(ReInput.controllers.Joysticks,out warning);
                if(warning!=null){End(warning,true);return;}
                if(candidate.Button==null)return;
            }
            else if(!ReadKeys(input,out candidate.Keyboard) || Reserved(Listening,candidate.Keyboard))return;
            for(int i=0;i<Items.Length;i++)
            {
                if(i==Listening)continue;
                if(Stick ? candidate.Button.Conflicts(Items[i].Button) :
                        SameChord(candidate.Keyboard,Items[i].Keyboard))
                {
                    End("Already assigned to "+FlightShortcuts.Titles[i]+". Clear that slot first.",true);
                    return;
                }
            }
            string command=FlightShortcuts.Titles[Listening];
            try{
                string name=NativeUse(candidate,Stick);
                if(name!=null)warning="Also bound in Nuclear Option to "+name+". Both actions can run. Choose another input or save to keep it.";
            }
            catch(Exception){
                warning="The native controls are unavailable. Check for conflicts before saving.";
            }
            Items[Listening]=candidate;
            End(warning ?? command+" set. Save controls to apply.",warning!=null);
        }

        private bool Reserved(int index,KeyboardShortcut key)
        {
            if(key.MainKey==KeyCode.None || live.Reserved==null || !live.Reserved(key))return false;
            End(FlightShortcuts.Titles[index]+" uses "+Caption(key)+". TracerCam already uses this shortcut. Choose another.",true);
            return true;
        }

        internal static bool SameChord(KeyboardShortcut left,KeyboardShortcut right)
        {
            return left.MainKey==right.MainKey && !left.Modifiers.Except(right.Modifiers).Any() &&
                !right.Modifiers.Except(left.Modifiers).Any();
        }

        // Look through the player's own maps, including flight maps disabled by Options.
        // The editor has no authority to unbind, replace or persist native actions.
        private static string NativeUse(Shortcut item,bool stick)
        {
            var player=GameManager.playerInput;
            if(!ReInput.isReady || player==null)throw new InvalidOperationException();
            var key=item.Keyboard.MainKey;
            bool mouse=key>=KeyCode.Mouse0 && key<=KeyCode.Mouse6;
            var type=stick?ControllerType.Joystick:mouse?ControllerType.Mouse:ControllerType.Keyboard;
            var device=stick ? item.Button.Match(ReInput.controllers.Joysticks) : null;
            if(stick && device==null)throw new InvalidOperationException();
            foreach(var map in player.controllers.maps.GetAllMaps()){
                if(map.controllerType!=type || (stick && map.controllerId!=device.id))continue;
                foreach(var control in map.ElementMaps){
                    if(!control.enabled || control.elementType!=ControllerElementType.Button)continue;
                    bool match=stick?control.elementIdentifierId==item.Button.Element:
                        mouse?control.elementIndex==(int)key-(int)KeyCode.Mouse0:control.keyCode==key;
                    if(!match)continue;
                    var action=ReInput.mapping.GetAction(control.actionId);
                    if(action!=null)return action.name;
                }
            }
            return null;
        }
    }
}
