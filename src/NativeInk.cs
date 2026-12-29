using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    // Native HUD glyphs can be monochrome intensity masks with no alpha.
    // Reuse the stock UI blend state. Never modify a shared material or sprite.
    internal static class NativeInk
    {
        private const string Additive="Unlit/AdditiveTextShader";
        private static Material borrowed, fallback;
        internal static void Bind(Image display)
        {
            var material=display ? display.material : null;
            borrowed=material && material.shader && material.shader.name==Additive ? material : null;
        }
        internal static bool NeedsBlend(Sprite sprite)
        {
            if(!sprite || !sprite.texture)return false;
            var format=sprite.texture.format;
            return format==TextureFormat.DXT1 || format==TextureFormat.DXT1Crunched || format==TextureFormat.RGB24;
        }
        internal static Material For(Sprite sprite)
        {
            if(!NeedsBlend(sprite))return null;
            if(borrowed)return borrowed;
            if(!fallback)
            {
                var shader=Shader.Find(Additive);
                if(shader && shader.isSupported)fallback=new Material(shader)
                    {name="Flightview instrument blend",hideFlags=HideFlags.HideAndDontSave};
            }
            return fallback;
        }
        internal static bool CanShow(Sprite sprite)
        {
            return sprite && sprite.texture && (!NeedsBlend(sprite) || For(sprite));
        }
        internal static void Release()
        {
            borrowed=null;
            if(fallback)Object.Destroy(fallback);
            fallback=null;
        }
    }
}
