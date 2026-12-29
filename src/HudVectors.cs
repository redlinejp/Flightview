using System.Collections.Generic;
using UnityEngine;

namespace Flightview
{
    // Original stroke geometry. Paths use a 100-unit, top-down design space.
    internal sealed class HudVectors
    {
        private readonly int width, height;
        private readonly Color32[] ink;
        private HudVectors(int w,int h) { width=w; height=h; ink=new Color32[w*h]; }
        private void Line(float x,float y,float u,float v,float stroke)
        {
            var a=new Vector2(x*(width-1)/100,y*(height-1)/100);
            var b=new Vector2(u*(width-1)/100,v*(height-1)/100);
            var ab=b-a;
            for(int j=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y)-stroke)); j<=Mathf.Min(height-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y)+stroke)); j++)
            for(int i=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x)-stroke)); i<=Mathf.Min(width-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x)+stroke)); i++) {
                var ap=new Vector2(i,j)-a;
                float distance=(ap-ab*Mathf.Clamp01(Vector2.Dot(ap,ab)/Mathf.Max(.001f,ab.sqrMagnitude))).magnitude;
                byte coverage=(byte)(255*Mathf.Clamp01(stroke*.5f+.5f-distance));
                int index=(height-1-j)*width+i;
                if(coverage>ink[index].a) ink[index]=new Color32(255,255,255,coverage);
            }
        }
        private void Path(float stroke,params float[] points)
        {
            for(int i=2;i<points.Length;i+=2) Line(points[i-2],points[i-1],points[i],points[i+1],stroke);
        }
        // Small map contacts lose hollow outlines when zoomed out. A solid face
        // with an antialiased perimeter keeps the silhouette readable at 10 px.
        private void Fill(params float[] points)
        {
            var cuts = new float[points.Length / 2];
            for (int row = 0; row < height; ++row)
            {
                float y = row * 100f / (height - 1);
                int n = 0;
                for (int i = 0, j = points.Length - 2; i < points.Length; j = i, i += 2)
                {
                    float a = points[j + 1], b = points[i + 1];
                    if ((a > y) == (b > y)) continue;
                    cuts[n++] = Mathf.Lerp(points[j], points[i], (y - a) / (b - a));
                }
                System.Array.Sort(cuts, 0, n);
                int offset = (height - 1 - row) * width;
                for (int k = 1; k < n; k += 2)
                {
                    int first = Mathf.CeilToInt(cuts[k - 1] * (width - 1) / 100f);
                    int last = Mathf.FloorToInt(cuts[k] * (width - 1) / 100f);
                    for (int x = first; x <= last; ++x) ink[offset + x] = new Color32(255,255,255,255);
                }
            }
            Path(1.3f, points);
            Line(points[points.Length - 2], points[points.Length - 1], points[0], points[1], 1.3f);
        }

        private void Corners(float inset, float length, float stroke)
        {
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                float x = 50 + sx * (50 - inset), y = 50 + sy * (50 - inset);
                Path(stroke, x - sx * length, y, x, y, x, y - sy * length);
            }
        }
        private void Arc(float radius, float start, float end, float stroke, float centerY = 50)
        {
            Vector2 previous = new Vector2();
            int steps = width >= 512 ? 144 : 72;
            for (int i = 0; i <= steps; i++)
            {
                float angle = Mathf.Lerp(start, end, i / (float)steps) * Mathf.Deg2Rad;
                var next = new Vector2(50f + radius * Mathf.Sin(angle), centerY - radius * Mathf.Cos(angle));
                if (i > 0) Line(previous.x, previous.y, next.x, next.y, stroke);
                previous = next;
            }
        }

        private Texture2D Finish(string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = "Flightview vector " + name,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Trilinear,
                mipMapBias = -.35f
            };
            // Straight-alpha blending expects white under transparent pixels too.
            // Otherwise minified marks acquire a gray fringe from the mip chain.
            for (int i = 0; i < ink.Length; i++)
                if (ink[i].a == 0) ink[i] = new Color32(255, 255, 255, 0);
            texture.SetPixels32(ink);
            texture.Apply(true, true);
            return texture;
        }

        internal static void Create(Dictionary<string, Texture2D> textures)
        {
            foreach (string name in new[] {
                "missileChevron",
                "mapOwnship", "mapAir", "mapSurface", "mapShip", "mapMissile", "mapUnknown", "mapSelected", "mapObjective",
                "captureBase",
                "solid", "radarRingLarge", "radarRingMedium", "radarRingSmall", "sector", "gridLines",
                "nozzleFrame", "nozzleNeedle", "nozzleCommand"})
            {
                int size = name.StartsWith("radarRing") || name == "sector" || name == "gridLines" ? 512 : 128;
                var p = new HudVectors(size, size);
                switch (name)
                {
                    case "missileChevron":
                        p.Fill(50,4,83,65,62,56,50,32,38,56,17,65);
                        p.Line(50,53,50,91,14);
                        break;
                    case "mapOwnship":
                        // The pilot's pointer has an aft notch and a clear
                        // forward tip that stays visible over stacked contacts.
                        p.Fill(50,2,93,94,50,73,7,94);
                        p.Line(50,33,50,95,10);
                        break;
                    case "mapAir":
                        p.Fill(50,5,90,87,50,67,10,87);
                        break;
                    case "mapSurface":
                        p.Fill(15,15,85,15,85,85,15,85);
                        break;
                    case "mapShip":
                        p.Fill(50,4,73,33,73,83,63,92,37,92,27,83,27,33);
                        break;
                    case "mapMissile":
                        p.Fill(50,3,76,50,59,44,59,91,41,91,41,44,24,50);
                        break;
                    case "mapUnknown":
                        p.Path(12,50,14,86,50,50,86,14,50,50,14);
                        break;
                    case "mapSelected":
                        p.Corners(7,20,6);
                        break;
                    case "mapObjective":
                        for(int i=0;i<4;i++)p.Arc(44,90*i+8,90*i+82,7);
                        break;
                    case "captureBase":
                        // Runway in a split compass rose, distinct from all unit frames.
                        p.Arc(44,26,154,6);
                        p.Arc(44,206,334,6);
                        p.Line(40,18,29,82,7);
                        p.Line(60,18,71,82,7);
                        p.Line(50,26,50,38,5);
                        p.Line(50,53,50,68,5);
                        break;
                    case "solid":
                        for (int i = 0; i < p.ink.Length; i++) p.ink[i] = new Color32(255,255,255,255);
                        break;
                    case "gridLines":
                        for (int i = 1; i < 10; i++)
                        {
                            p.Line(i*10,0,i*10,100,i==5 ? 1.65f : .9f);
                            p.Line(0,i*10,100,i*10,i==5 ? 1.65f : .9f);
                        }
                        break;
                    case "sector":
                        const float origin = 200f / 3f;
                        p.Path(2.6f,0,0,50,origin,100,0);
                        p.Line(0,origin,100,origin,2.1f);
                        p.Line(50,0,50,100,2.1f);
                        break;
                    case "radarRingLarge": p.Arc(49.5f,0,360,2.65f); break;
                    case "radarRingMedium": p.Arc(49.25f,0,360,5.3f); break;
                    case "radarRingSmall": p.Arc(48.75f,0,360,10.6f); break;
                    case "nozzleFrame":
                        p.Arc(40,90,270,3.2f);
                        for (int i = 0; i <= 6; i++) {
                            float angle = (90 + 30*i) * Mathf.Deg2Rad;
                            float x = Mathf.Sin(angle), y = -Mathf.Cos(angle);
                            float r = i % 3 == 0 ? 47 : 44;
                            p.Line(50+39*x,50+39*y,50+r*x,50+r*y,3.7f);
                        }
                        break;
                    case "nozzleNeedle":
                        p.Fill(12,46,69,46,69,40,90,50,69,60,69,54,12,54);
                        break;
                    case "nozzleCommand":
                        p.Path(5,65,33,91,50,65,67);
                        p.Line(13,50,38,50,5);
                        break;
                }
                textures.Add(name, p.Finish(name));
            }
        }
    }
}
