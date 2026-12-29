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
        private readonly Dictionary<string, Sprite> airframes = new Dictionary<string, Sprite>();
        private readonly Dictionary<Role, Sprite> stores = new Dictionary<Role, Sprite>();
        private readonly Dictionary<Sprite, Rect> inkBounds = new Dictionary<Sprite, Rect>();
        private readonly Dictionary<Sprite,Sprite> interiors = new Dictionary<Sprite,Sprite>();
        internal Sprite Interior(Sprite edge)
        {
            Sprite fill;
            return edge && interiors.TryGetValue(edge,out fill) ? fill : null;
        }
        internal Sprite Aircraft(string key, Bounds size)
        {
            Sprite icon;
            if (airframes.TryGetValue(key, out icon)) return icon;
            float aspect = Mathf.Clamp(size.size.x / Mathf.Max(1f, size.size.z), .40f, 1.75f);
            var drawing = aspect <= 1f
                ? new Drawing(Mathf.RoundToInt(256 * aspect), 256)
                : new Drawing(256, Mathf.RoundToInt(256 / aspect));
            switch (key)
            {
                case "UFO": Saucer(drawing); break;
                case "AttackHelo1": Helicopter(drawing, false); break;
                case "UtilityHelo1": Helicopter(drawing, true); break;
                case "QuadVTOL1": Transport(drawing); break;
                case "Darkreach":
                case "FastBomber1": FlyingWing(drawing, key == "Darkreach"); break;
                case "COIN": Cricket(drawing); break;
                case "CI-22B": TwinBoom(drawing); break;
                case "CAS1": Brawler(drawing); break;
                case "EW1": Medusa(drawing); break;
                default: Fighter(drawing, key); break;
            }
            icon = Finish(drawing, "airframe " + key);
            airframes.Add(key, icon);
            return icon;
        }

        // Classify using the live store definition. Identical roles deliberately share a glyph.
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
            var d = new Drawing(width, height, height == 128 ? 7f : 0f);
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
                    d = new Drawing(128,128,10.5f);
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

        private static void Fighter(Drawing d, string key)
        {
            switch (key)
            {
                case "Fighter1":
                    d.SymmetricBody(50,4,45,13,42,27,35,41,6,66,9,75,38,66,39,78,
                        24,89,26,96,43,91,44,97,50,97);
                    d.MirrorDetail(42,39,38,53,38,64,42,69);
                    d.MirrorDetail(39,75,35,88,41,86);
                    break;
                case "Multirole1":
                    d.SymmetricBody(50,4,46,11,42,25,30,27,23,34,41,33,39,43,6,70,
                        8,78,37,70,39,77,27,88,28,94,43,90,44,97,50,97);
                    d.MirrorDetail(39,45,32,58,13,72);
                    d.MirrorDetail(41,70,37,86,42,86);
                    break;
                case "VTOLTrainer1":
                    d.SymmetricBody(50,5,45,10,42,23,41,38,34,42,6,48,6,59,35,63,
                        39,73,31,84,24,89,25,95,43,91,44,97,50,97);
                    d.MirrorDetail(41,46,33,55,11,55);
                    d.MirrorDetail(44,68,39,76,42,85,47,85);
                    break;
                case "trainer":
                    d.SymmetricBody(50,5,46,11,44,22,43,40,6,45,6,57,42,65,43,80,
                        29,87,30,93,46,91,47,97,50,97);
                    d.MirrorDetail(11,53,34,58,42,58);
                    d.Detail(45,29,55,29);
                    d.Detail(50,77,50,94);
                    break;
                default:
                    // Slim single-engine planform used by the Vortex and unknown fighters.
                    d.SymmetricBody(50,4,46,13,43,26,42,38,31,49,7,66,10,74,40,63,
                        42,79,30,90,32,96,45,90,46,97,50,97);
                    d.MirrorDetail(39,44,34,54,16,67);
                    d.Detail(50,73,50,94);
                    break;
            }
            d.Detail(50,14,54,22,54,36,46,36,46,22,50,14);
        }

        private static void Brawler(Drawing d)
        {
            d.SymmetricBody(50,5,45,10,42,23,41,38,6,44,4,54,9,58,35,58,38,64,
                37,79,21,87,22,94,46,90,50,97);
            d.Detail(47,18,53,18,54,30,46,30,47,18);
            d.MirrorDetail(10,52,33,51,40,47);
            d.MirrorDetail(37,61,42,56,46,60,46,78,43,83,39,82,38,76,37,61);
            d.MirrorDetail(29,89,36,86,39,76);
        }

        // The brief native-image fallback uses the outline of the CI-22B
        // from the project's top view. Keep the gap between its booms open.
        private static void TwinBoom(Drawing d)
        {
            d.SymmetricBody(50,3,48,3,47,6,46,14,46,27,44,32,41,34,
                4,34,4,52,33,52,45,56,47,57,49,63,50,65);
            d.MirrorPath(33,52,34,58,35,84,37,84,37,54);
            d.Body(35,84,65,84,65,91,63,97,37,97,35,91);
            d.MirrorDetail(36,78,36,94);
            d.Detail(36,91,64,91);
            d.Detail(47,28,47,14,48,9,52,9,53,14,53,28,47,28);
            d.Detail(47,16,53,16);
            d.MirrorDetail(5,46,33,46,33,52);
            d.MirrorDetail(45,34,45,54);
            d.Detail(42,60,58,60);
        }

        private static void Cricket(Drawing d)
        {
            d.SymmetricBody(50,8,45,13,43,27,43,39,29,39,6,46,5,54,12,57,42,61,
                45,79,29,85,30,93,46,90,48,96,50,96);
            d.Path(39,9,61,9);
            d.Detail(48,21,52,21,55,34,45,34,48,21);
            d.MirrorDetail(11,50,37,53,42,50);
            d.Detail(50,72,50,92);
        }

        private static void Medusa(Drawing d)
        {
            d.SymmetricBody(50,5,44,12,42,23,41,36,31,33,27,38,7,47,4,57,35,58,
                38,66,42,64,44,79,25,88,26,94,46,91,50,97);
            d.Detail(46,20,54,20,55,25,45,25,46,20);
            d.MirrorDetail(28,40,34,38,37,43,36,54,29,54,27,49,28,40);
            d.MirrorDetail(12,53,25,52);
            d.Detail(50,36,50,66);
        }

        private static void FlyingWing(Drawing d, bool wide)
        {
            if (wide)
                d.SymmetricBody(50,12,41,17,11,53,4,67,23,63,33,74,42,69,50,90);
            else
                d.SymmetricBody(50,4,43,11,14,55,4,68,19,72,29,69,36,75,42,70,50,94);
            d.MirrorDetail(46,31,42,47,38,54,22,56);
            d.MirrorDetail(47,51,45,64,46,75);
            d.Detail(45,26,50,23,55,26);
        }

        private static void Helicopter(Drawing d, bool transport)
        {
            if (transport)
                d.SymmetricBody(50,8,40,13,35,24,35,47,30,50,31,59,38,60,
                    43,70,46,82,33,89,34,96,50,92);
            else
                d.SymmetricBody(50,8,44,17,42,31,40,47,17,53,18,59,40,56,
                    43,65,46,83,34,88,35,96,50,92);
            d.Detail(45,19,55,19,57,29,43,29,45,19);
            d.Detail(6,43,94,43);
            d.Detail(15,32,85,54);
            d.Ellipse(50,43,5,5);
            d.Detail(46,69,54,69);
        }

        private static void Transport(Drawing d)
        {
            d.SymmetricBody(50,5,42,10,36,21,34,34,34,71,38,84,45,95,50,97);
            d.Detail(43,21,57,21);
            d.Detail(42,75,58,75);
            d.MirrorDetail(35,29,18,25,18,34,34,38);
            d.MirrorDetail(34,62,18,70,18,78,36,75);
            foreach (int x in new[] { 18, 82 })
                foreach (int y in new[] { 25, 75 })
                {
                    d.Ellipse(x,y,14,12);
                    d.Detail(x-9,y,x+9,y);
                    d.Detail(x,y-7,x,y+7);
                }
        }

        private static void Saucer(Drawing d)
        {
            d.Ellipse(50,50,45,43);
            d.Ellipse(50,50,18,18);
            d.Detail(43,23,50,20,57,23);
            d.MirrorDetail(22,35,18,50,22,65,31,74);
        }

        private Sprite Finish(Drawing drawing, string name)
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

        private sealed class Drawing
        {
            private readonly int width, height;
            private readonly Color32[] pixels;
            private readonly float lineWidth;
            internal Rect Bounds { get; private set; }

            internal Drawing(int width, int height, float lineWidth = 0)
            {
                this.width = width;
                this.height = height;
                pixels = new Color32[width * height];
                this.lineWidth = lineWidth > 0 ? lineWidth : Mathf.Clamp(height * .018f, 3f, 5.5f);
                // Preserve the straight-alpha tint through the mip chain at narrow pylon sizes.
                var transparentInk = new Color32(255, 255, 255, 0);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = transparentInk;
            }

            internal void Path(params float[] points)
            {
                Stroke(points, false, 1f, 255);
            }

            internal void Detail(params float[] points)
            {
                Stroke(points, false, .76f, 187);
            }

            internal void MirrorDetail(params float[] left)
            {
                Stroke(left, false, .76f, 187);
                Stroke(left, true, .76f, 187);
            }

            internal void MirrorPath(params float[] left)
            {
                Stroke(left, false, 1f, 255);
                Stroke(left, true, 1f, 255);
            }

            private void Stroke(float[] points, bool mirror, float width, byte alpha)
            {
                for (int i = 2; i < points.Length; i += 2)
                {
                    float fromX = mirror ? 100f - points[i - 2] : points[i - 2];
                    float toX = mirror ? 100f - points[i] : points[i];
                    Line(Point(fromX, points[i - 1]), Point(toX, points[i + 1]), width, alpha);
                }
            }

            // Compose a single outer contour from a half-projection between nose and tail.
            // The two centerline vertices are shared rather than stroked twice.
            internal void SymmetricBody(params float[] left)
            {
                var contour = new float[2 * left.Length - 4];
                Array.Copy(left, contour, left.Length);
                int index = left.Length;
                for (int i = left.Length - 4; i >= 2; i -= 2)
                {
                    contour[index++] = 100f - left[i];
                    contour[index++] = left[i + 1];
                }
                Body(contour);
            }

            internal void Body(params float[] points)
            {
                var vertices = new Vector2[points.Length / 2];
                for (int i = 0; i < vertices.Length; i++) vertices[i] = Point(points[i*2], points[i*2+1]);
                float minX = width, minY = height, maxX = 0, maxY = 0;
                foreach (var vertex in vertices)
                {
                    minX = Mathf.Min(minX, vertex.x); maxX = Mathf.Max(maxX, vertex.x);
                    minY = Mathf.Min(minY, vertex.y); maxY = Mathf.Max(maxY, vertex.y);
                }
                for (int y = Mathf.FloorToInt(minY); y <= maxY; y++)
                    for (int x = Mathf.FloorToInt(minX); x <= maxX; x++)
                    {
                        bool inside = false;
                        for (int i = 0, j = vertices.Length - 1; i < vertices.Length; j = i++)
                        {
                            Vector2 a = vertices[i], b = vertices[j];
                            if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x)
                                inside = !inside;
                        }
                        if (inside) Put(x, y, 31);
                    }
                for (int i = 0, j = vertices.Length - 1; i < vertices.Length; j = i++)
                    Line(vertices[j], vertices[i]);
            }

            internal void Ellipse(float x, float y, float rx, float ry)
            {
                Vector2 start = Point(x + rx, y);
                for (int step = 1; step <= 48; step++)
                {
                    float a = step * Mathf.PI / 24f;
                    Vector2 next = Point(x + rx * Mathf.Cos(a), y + ry * Mathf.Sin(a));
                    Line(start, next);
                    start = next;
                }
            }

            private Vector2 Point(float x, float y) { return new Vector2(x * (width-1) / 100f, y * (height-1) / 100f); }

            private void Line(Vector2 a, Vector2 b, float weight = 1f, byte alpha = 255)
            {
                Vector2 delta = b - a;
                float inv = 1f / Mathf.Max(.001f, delta.sqrMagnitude);
                float rim = lineWidth * weight * .5f + .5f;
                int left = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - rim));
                int right = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + rim));
                int top = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - rim));
                int bottom = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + rim));
                for (int y = top; y <= bottom; y++)
                    for (int x = left; x <= right; x++)
                    {
                        var difference = new Vector2(x, y) - a;
                        float distance = (difference - delta * Mathf.Clamp01(Vector2.Dot(difference, delta) * inv)).magnitude;
                        Put(x, y, (byte)(alpha * Mathf.Clamp01(rim - distance)));
                    }
            }

            private void Put(int x, int top, byte alpha)
            {
                int index = (height-1-top) * width + x;
                if (pixels[index].a < alpha) pixels[index] = new Color32(255,255,255,alpha);
            }

            internal Texture2D CreateTexture(string name)
            {
                int left = width, bottom = height, right = 0, top = 0;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[y*width+x].a < 8) continue;
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x+1);
                        bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y+1);
                    }
                Bounds = Rect.MinMaxRect((float)left/width, (float)bottom/height, (float)right/width, (float)top/height);
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
                texture.name = "Flightview stores " + name;
                texture.hideFlags = HideFlags.HideAndDontSave;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Trilinear;
                texture.SetPixels32(pixels);
                texture.Apply(true, true);
                return texture;
            }
        }
    }
}
