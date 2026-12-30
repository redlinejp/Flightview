using System;
using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    // Original vector fallbacks for incomplete or modded loadouts.
    internal sealed partial class StoreGlyphs : IDisposable
    {
        private enum Role
        {
            AirMissile, SurfaceMissile, AntiRadar, Cruise, RocketPod, Gun, GunPod, Bomb, GlideBomb,
            Nuclear, Energy, Sensor, Jammer, Personnel, Hook, Payload, Flare, Chaff, Shield, Damage
        }
        private readonly Dictionary<Role, Sprite> stores = new Dictionary<Role, Sprite>();
        private readonly Dictionary<Sprite, Rect> inkBounds = new Dictionary<Sprite, Rect>();
        private readonly Dictionary<Sprite,Sprite> interiors = new Dictionary<Sprite,Sprite>();
        internal Sprite Interior(Sprite edge)
        {
            Sprite fill;
            return edge && interiors.TryGetValue(edge,out fill) ? fill : null;
        }
        internal Sprite Weapon(WeaponInfo info)
        {
            if (!info || info.hideInDisplay) return null;
            string name = info.name;
            string shortName = info.shortName ?? "";
            Role role;
            if (Contains(name, "shield")) role = Role.Shield;
            else if (info.sling) role = Role.Hook;
            else if (info.troops) role = Role.Personnel;
            else if (info.cargo) role = Role.Payload;
            else if (info.gun) role = Contains(name, "pod") || Contains(shortName, "pod") ||
                Contains(name, "GP06_Crossfire") ? Role.GunPod : Role.Gun;
            else if (info.nuclear) role = Role.Nuclear;
            else if (info.energy) role = Role.Energy;
            else if (info.jammer) role = Role.Jammer;
            else if (info.glideBomb) role = Role.GlideBomb;
            else if (info.bomb) role = Role.Bomb;
            else if (Contains(name, "rocket")) role = Role.RocketPod;
            else if (Contains(name, "flare") || Contains(name, "smoke")) role = Role.Flare;
            else if (Contains(name, "scanner") || Contains(name, "radome")) role = Role.Sensor;
            else if (info.missile)
            {
                if (Contains(name, "cruise") || Contains(name, "ashm")) role = Role.Cruise;
                else if (info.effectiveness.antiRadar > info.effectiveness.antiSurface) role = Role.AntiRadar;
                else role = info.effectiveness.antiAir >= info.effectiveness.antiSurface &&
                    info.effectiveness.antiAir > 0 ? Role.AirMissile : Role.SurfaceMissile;
            }
            else role = Role.Payload;
            return Glyph(role);
        }

        private static bool Contains(string value, string token)
        {
            return !string.IsNullOrEmpty(value) && value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal Sprite Countermeasure(Countermeasure system)
        {
            if (!system) return null;
            if (NativeInk.CanShow(system.displayImage)) return system.displayImage;
            if (system is ChaffEjector) return Glyph(Role.Chaff);
            return Glyph(system is RadarJammer || system.chargeable ? Role.Jammer : Role.Flare);
        }

        internal Sprite Damage { get { return Glyph(Role.Damage); } }
        internal Rect Ink(Sprite sprite) { Rect bounds; return inkBounds.TryGetValue(sprite, out bounds) ? bounds : new Rect(0,0,1,1); }

        private Sprite Glyph(Role role)
        {
            Sprite sprite;
            if (stores.TryGetValue(role, out sprite)) return sprite;
            int width;
            switch (role)
            {
                case Role.AirMissile:
                case Role.Gun: width = 64; break;
                case Role.SurfaceMissile:
                case Role.AntiRadar:
                case Role.Cruise: width = 90; break;
                case Role.Damage:
                case Role.Personnel:
                case Role.Jammer:
                case Role.Flare:
                case Role.Chaff:
                case Role.Shield:
                case Role.Sensor: width = 128; break;
                default: width = 108; break;
            }
            int height = role == Role.Damage || role == Role.Personnel || role == Role.Jammer ||
                role == Role.Flare || role == Role.Chaff || role == Role.Sensor || role == Role.Shield ? 128 : 248;
            // These marks need to stay legible in the small countermeasure and damage slots.
            var d = new GlyphDrawing(width, height, height == 128 ? 7f : 0f);
            switch (role)
            {
                case Role.AirMissile:
                    d.SymmetricBody(50,4,38,24,38,42,25,52,25,59,38,57,38,73,
                        9,88,9,95,36,92,38,97,50,97);
                    d.Detail(38,30,62,30);
                    d.Detail(38,80,62,80);
                    break;
                case Role.SurfaceMissile:
                    d.SymmetricBody(50,5,36,11,29,22,29,59,11,69,11,78,29,73,
                        29,85,17,90,17,96,39,94,50,94);
                    d.Detail(30,29,70,29);
                    d.Detail(30,82,70,82);
                    break;
                case Role.AntiRadar:
                    d.SymmetricBody(50,5,33,19,33,43,17,51,17,58,33,53,33,73,
                        10,84,10,95,32,91,38,97,50,97);
                    d.Path(43,22,50,16,57,22);
                    d.Detail(34,34,66,34);
                    d.Detail(34,82,66,82);
                    break;
                case Role.Cruise:
                    d.SymmetricBody(50,4,39,8,30,18,30,43,6,52,6,60,30,56,30,79,
                        14,86,14,94,34,91,40,96,50,96);
                    d.Detail(32,24,68,24);
                    d.Detail(33,71,67,71);
                    d.Detail(43,78,43,92);
                    d.Detail(57,78,57,92);
                    break;
                case Role.RocketPod:
                    d.SymmetricBody(50,6,28,6,18,14,12,28,12,83,21,94,37,97,50,97);
                    d.Path(13,31,87,31);
                    d.Detail(14,80,86,80);
                    for (int rail = 32; rail <= 68; rail += 18) d.Detail(rail,39,rail,73);
                    break;
                case Role.Gun:
                    d.SymmetricBody(50,6,31,6,31,36,23,44,23,52,9,61,9,89,26,97,50,97);
                    d.Detail(50,10,50,37);
                    d.Path(10,72,90,72);
                    d.Detail(30,85,70,85);
                    break;
                case Role.GunPod:
                    d.SymmetricBody(50,3,41,3,41,17,28,20,16,37,16,73,24,88,38,96,50,96);
                    d.Path(19,40,81,40);
                    d.Detail(27,70,73,70);
                    d.Detail(34,43,34,66);
                    d.Detail(66,43,66,66);
                    break;
                case Role.Bomb:
                case Role.GlideBomb:
                case Role.Nuclear:
                    d.SymmetricBody(50,5,39,9,31,17,26,31,26,60,34,73,34,80,
                        16,90,16,96,38,96,46,91,50,91);
                    d.Detail(28,31,72,31);
                    d.Path(36,75,64,75);
                    if (role == Role.GlideBomb)
                    {
                        d.MirrorPath(27,37,5,57,5,67,27,57);
                    }
                    else if (role == Role.Nuclear)
                    {
                        d.Path(50,39,67,55,50,69,33,55,50,39);
                        d.Detail(50,47,50,63);
                    }
                    break;
                case Role.Energy:
                    d.SymmetricBody(50,8,29,8,14,25,14,78,26,93,50,93);
                    d.Path(54,25,36,54,52,54,43,76,66,44,50,44,54,25);
                    break;
                case Role.Shield:
                    d.Body(50,8,86,21,84,56,74,73,50,92,26,73,16,56,14,21,50,8);
                    d.Detail(50,20,50,77);
                    break;
                case Role.Sensor:
                    d.Path(17,32,17,17,32,17); d.Path(68,17,83,17,83,32);
                    d.Path(17,68,17,83,32,83); d.Path(68,83,83,83,83,68);
                    d.Ellipse(50,50,17,17);
                    break;
                case Role.Jammer:
                    // The stock ECM symbol is an open arc crossed by a signal.
                    // Leave enough air around the acute corners at 1280 x 800.
                    d = new GlyphDrawing(128,128,10.5f);
                    d.Path(25,12,18,19,12,29,9,40,9,51,12,62,18,72,26,80,36,86,47,89,
                        58,89,69,86,79,80,84,75);
                    d.Path(16,67,50,33,50,65,91,24);
                    break;
                case Role.Flare:
                    d.Path(50,10,59,39,87,49,59,58,50,88,41,58,13,49,41,39,50,10);
                    break;
                case Role.Chaff:
                    d.MirrorPath(13,37,21,25,34,25);
                    d.MirrorPath(13,63,21,75,34,75);
                    d.Path(30,56,40,44); d.Path(45,56,55,44); d.Path(60,56,70,44);
                    break;
                case Role.Personnel:
                    d.Ellipse(50,25,10,11);
                    d.Path(28,86,32,61,41,50,59,50,68,61,72,86);
                    d.Detail(23,61,29,49,36,45);
                    d.Detail(77,61,71,49,64,45);
                    break;
                case Role.Hook:
                    d.Path(50,24,50,47,67,53,75,66,74,79,65,90,51,95,35,91,26,80,26,69,35,62);
                    d.Ellipse(50,15,12,10);
                    break;
                case Role.Damage:
                    d.Body(50,11,89,78,82,88,18,88,11,78);
                    d.Path(50,37,50,56); d.Path(47,70,53,70);
                    break;
                default:
                    d.SymmetricBody(50,13,24,13,12,26,12,83,24,94,50,94);
                    d.Path(13,32,35,43,65,43,87,32);
                    d.Detail(50,45,50,91);
                    d.Detail(26,70,74,70);
                    break;
            }
            sprite = Finish(d, role.ToString());
            stores.Add(role, sprite);
            return sprite;
        }

        private Sprite Finish(GlyphDrawing drawing, string name)
        {
            Texture2D texture = drawing.CreateTexture(name);
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            sprite.name = texture.name;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            inkBounds.Add(sprite, drawing.Bounds);
            return sprite;
        }

        partial void ReleaseModels();

        public void Dispose()
        {
            ReleaseModels();
            foreach (var sprite in inkBounds.Keys)
            {
                UnityEngine.Object.Destroy(sprite.texture);
                UnityEngine.Object.Destroy(sprite);
            }
            inkBounds.Clear();
            interiors.Clear();
            stores.Clear();
            airframes.Clear();
        }
    }
}
