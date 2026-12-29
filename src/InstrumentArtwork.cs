using UnityEngine;

namespace Flightview
{
    // The pilot reads the same layout in both modes. Strokes are in logical pixels.
    internal static class InstrumentArtwork
    {
        private const float Fine = 1.75f;
        private const float Strong = 2.3f;

        internal static void Readout(Rect box, bool right, Color ink)
        {
            float outer = right ? box.xMax : box.xMin;
            float direction = right ? -1f : 1f;
            float inner = outer + direction * box.width;
            float shoulder = inner - direction * (box.height * .5f);
            float top = box.yMin;
            float bottom = box.yMax;
            float middle = box.center.y;
            Color frame = Tone(ink, .76f);
            Color pointer = Tone(ink, .94f);

            Horizontal(outer, shoulder, top, Fine, frame);
            Horizontal(outer, shoulder, bottom, Fine, frame);
            Vertical(outer, top, bottom, Strong, ink);
            float tip = inner;
            Line(new Vector2(shoulder, top), new Vector2(tip, middle), Strong, pointer);
            Line(new Vector2(tip, middle), new Vector2(shoulder, bottom), Strong, pointer);
        }

        internal static void Gauge(float x, Rect panel, bool left, float origin, float value, Color ink)
        {
            float direction = left ? 1f : -1f;
            float top = panel.yMin + 1.25f;
            float bottom = panel.yMax - 1.25f;
            float center = x + direction * 8f;
            Vertical(x,top,bottom,Fine,Tone(ink,.9f));
            for (int tick=0;tick<=4;tick++)
            {
                float y=Mathf.Lerp(bottom,top,tick*.25f);
                bool cap=tick==0 || tick==4;
                Horizontal(x+(cap?0f:2f)*direction,x+(cap?18f:14f)*direction,y,
                    cap ? Strong : Fine,Tone(ink,cap?1f:.88f));
            }
            DrawFill(center,top,bottom,origin,value,ink);
        }

        private static void DrawFill(float center,float top,float bottom,float origin,float value,Color ink)
        {
            // The graduated rail marks quarters. The continuous fill makes the
            // value readable between ticks, including either side of fan neutral.
            float zero = Mathf.Lerp(bottom, top, Mathf.Clamp01(origin));
            float cursor = Mathf.Lerp(bottom, top, Mathf.Clamp01(value));
            Vertical(center, zero, cursor, 3.4f, Tone(ink, .9f));
            Horizontal(center - 3.5f, center + 3.5f, cursor, Strong, ink);
        }

        internal static void CompassTick(float x, float y, bool major, bool medium, Color ink)
        {
            Vertical(x, y, y + (major ? 10f : medium ? 8f : 6.5f), major ? 2.5f : 2f, ink);
        }

        internal static void StoreSelection(Rect row, Color ink)
        {
            float x=row.xMin+1f, y=row.center.y;
            Line(new Vector2(x,y-7),new Vector2(x+10,y),Strong,ink);
            Line(new Vector2(x+10,y),new Vector2(x,y+7),Strong,ink);
            Vertical(x,y-7,y+7,Fine,ink);
        }

        private static Color Tone(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }

        private static void Horizontal(float a, float b, float y, float width, Color color)
        {
            Fill(new Rect(Mathf.Min(a, b), y - width * .5f, Mathf.Abs(a - b), width), color);
        }

        private static void Vertical(float x, float a, float b, float width, Color color)
        {
            Fill(new Rect(x - width * .5f, Mathf.Min(a, b), width, Mathf.Abs(a - b)), color);
        }

        internal static void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            var direction = b - a;
            var previous = GUI.matrix;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            try
            {
                GUI.matrix = previous * Matrix4x4.TRS(a, Quaternion.Euler(0f, 0f, angle), Vector3.one);
                Fill(new Rect(-.35f, -width * .5f, direction.magnitude+.7f, width), color);
            }
            finally { GUI.matrix = previous; }
        }

        private static void Fill(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f || color.a <= 0f) return;
            var previous = GUI.color;
            try
            {
                GUI.color = color;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
            }
            finally { GUI.color = previous; }
        }
    }
}
