namespace Flightview
{
    // Convert the native font's signed distances to straight alpha before
    // generating mipmaps. Alpha 0.5 is the contour. A source texel spans
    // 1/(2*gradientScale) normalized distance in a TextCore SDF atlas.
    internal static class GlyphCoverage
    {
        internal static byte[] Table(bool distanceField, int padding)
        {
            var levels = new byte[256];
            int gradient = 1 + System.Math.Max(0, System.Math.Min(padding, 1024));
            for (int i = 0; i < levels.Length; ++i)
            {
                int alpha = distanceField ? 128 + (2*i - 255) * gradient : i;
                levels[i] = (byte)(alpha < 0 ? 0 : alpha > 255 ? 255 : alpha);
            }
            return levels;
        }
    }
}
