using System;
using UnityEngine;

namespace Flightview
{
    internal sealed class GlyphDrawing
    {
        private readonly int width, height;
        private readonly Color32[] pixels;
        private readonly float lineWidth;
        internal Rect Bounds { get; private set; }

        internal GlyphDrawing(int width, int height, float lineWidth = 0)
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
