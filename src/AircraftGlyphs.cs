using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    internal sealed partial class StoreGlyphs
    {
        private readonly Dictionary<string, Sprite> airframes = new Dictionary<string, Sprite>();

        internal Sprite Aircraft(string key, Bounds size)
        {
            Sprite icon;
            if (airframes.TryGetValue(key, out icon)) return icon;
            float aspect = Mathf.Clamp(size.size.x / Mathf.Max(1f, size.size.z), .40f, 1.75f);
            var drawing = aspect <= 1f
                ? new GlyphDrawing(Mathf.RoundToInt(256 * aspect), 256)
                : new GlyphDrawing(256, Mathf.RoundToInt(256 / aspect));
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

        private static void Fighter(GlyphDrawing d, string key)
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

        private static void Brawler(GlyphDrawing d)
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
        private static void TwinBoom(GlyphDrawing d)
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

        private static void Cricket(GlyphDrawing d)
        {
            d.SymmetricBody(50,8,45,13,43,27,43,39,29,39,6,46,5,54,12,57,42,61,
                45,79,29,85,30,93,46,90,48,96,50,96);
            d.Path(39,9,61,9);
            d.Detail(48,21,52,21,55,34,45,34,48,21);
            d.MirrorDetail(11,50,37,53,42,50);
            d.Detail(50,72,50,92);
        }

        private static void Medusa(GlyphDrawing d)
        {
            d.SymmetricBody(50,5,44,12,42,23,41,36,31,33,27,38,7,47,4,57,35,58,
                38,66,42,64,44,79,25,88,26,94,46,91,50,97);
            d.Detail(46,20,54,20,55,25,45,25,46,20);
            d.MirrorDetail(28,40,34,38,37,43,36,54,29,54,27,49,28,40);
            d.MirrorDetail(12,53,25,52);
            d.Detail(50,36,50,66);
        }

        private static void FlyingWing(GlyphDrawing d, bool wide)
        {
            if (wide)
                d.SymmetricBody(50,12,41,17,11,53,4,67,23,63,33,74,42,69,50,90);
            else
                d.SymmetricBody(50,4,43,11,14,55,4,68,19,72,29,69,36,75,42,70,50,94);
            d.MirrorDetail(46,31,42,47,38,54,22,56);
            d.MirrorDetail(47,51,45,64,46,75);
            d.Detail(45,26,50,23,55,26);
        }

        private static void Helicopter(GlyphDrawing d, bool transport)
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

        private static void Transport(GlyphDrawing d)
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

        private static void Saucer(GlyphDrawing d)
        {
            d.Ellipse(50,50,45,43);
            d.Ellipse(50,50,18,18);
            d.Detail(43,23,50,20,57,23);
            d.MirrorDetail(22,35,18,50,22,65,31,74);
        }
    }
}
