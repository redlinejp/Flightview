using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using NuclearOption.UIStyleSystem;

namespace Flightview
{
    internal static class HudTheme
    {
        internal static ColorTheme Colors { get { var g=ThemeManager.Active; return g ? g.ColorTheme : null; } }
        internal static Color Ink { get { var c=Colors; return c ? c.AllClear : Color.white; } }
        // Match the full-strength native alert and SHOOT swatch. The older
        // half-red plate disappeared against terrain and the under-stroke.
        internal static Color Friend { get { var c=Colors; return c ? c.HudUnitFriendly : Color.white; } }
        internal static Color Alert { get { var c=Colors; return c ? c.Alert : Color.red; } }
        internal static Color Warning { get { var c=Colors; return c ? c.Warning : Color.yellow; } }
        internal static Color MapBacking { get { var c=Colors; return Opacity(c?Color.Lerp(Color.black,c.MapBackground,.09f):Color.black,.67f); } }
        internal static Color Opacity(Color c,float a) { c.a*=a; return c; }
    }

    // Canvas batches and IMGUI share the same glyph metrics and coverage from the game's HUD font.
    internal sealed class NativeTypeface : IDisposable
    {
        internal struct Letter
        {
            internal Texture2D Atlas;
            internal float Advance,Left,Top,W,H;
            internal Rect Uv;
        }
        private CombatHUD hud;
        private TMP_Text sample;
        private static readonly System.Reflection.FieldInfo TargetText=HarmonyLib.AccessTools.Field(typeof(CombatHUD),"targetText");
        private readonly Dictionary<Texture2D,Texture2D> masks=new Dictionary<Texture2D,Texture2D>();
        internal TMP_FontAsset Font {
            get {
                var current = PhysicalLayer.Font;
                if (current) return current;
                if(!sample || hud!=CombatHUD.i) {
                    hud=CombatHUD.i; sample=hud && TargetText != null ? TargetText.GetValue(hud) as TMP_Text : null;
                }
                return sample && sample.font ? sample.font : TMP_Settings.defaultFontAsset;
            }
        }
        internal bool Character(TMP_FontAsset font,char value,out TMP_Character glyph) {
            glyph=null;
            if(!font) return false;
            if(font.characterLookupTable.TryGetValue(value,out glyph)) return true;
            int before=font.characterTable.Count;
            if(font.HasCharacter(value,true,true)) {
                if(font.characterLookupTable.TryGetValue(value,out glyph)) {
                    if(font.characterTable.Count!=before) {
                        var changed=font.atlasTextures[glyph.glyph.atlasIndex];
                        Texture2D old;
                        if(masks.TryGetValue(changed,out old)) { masks.Remove(changed); UnityEngine.Object.Destroy(old); }
                    }
                    return true;
                }
                if(font.fallbackFontAssetTable!=null)
                    foreach(var alternate in font.fallbackFontAssetTable)
                        if(alternate && alternate.characterLookupTable.TryGetValue(value,out glyph)) return true;
            }
            // Some stock HUD fonts omit the multiplication sign used by the salvo cue.
            if (value == '×' && font.characterLookupTable.TryGetValue('x', out glyph)) return true;
            if (value == '·' && font.characterLookupTable.TryGetValue('-', out glyph)) return true;
            return font.characterLookupTable.TryGetValue('?',out glyph);
        }
        internal Texture2D Mask(TMP_FontAsset font,int index) {
            var atlas=font.atlasTextures[index];
            Texture2D mask;
            if(masks.TryGetValue(atlas,out mask)) return mask;
            var old=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(atlas.width,atlas.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            try {
                Graphics.Blit(atlas,rt); RenderTexture.active=rt;
                mask=new Texture2D(atlas.width,atlas.height,TextureFormat.RGBA32,true,true);
                mask.ReadPixels(new Rect(0,0,atlas.width,atlas.height),0,0,false);
                var pixels=mask.GetPixels32();
                bool sdf=font.atlasRenderMode.ToString().IndexOf("SDF",StringComparison.OrdinalIgnoreCase)>=0;
                var coverage=GlyphCoverage.Table(sdf,font.atlasPadding);
                for(int i=0;i<pixels.Length;i++)
                    pixels[i]=new Color32(255,255,255,coverage[pixels[i].a]);
                mask.name="Flightview native text "+font.name; mask.hideFlags=HideFlags.HideAndDontSave;
                mask.wrapMode=TextureWrapMode.Clamp; mask.SetPixels32(pixels);
                mask.filterMode=FilterMode.Trilinear;
                mask.mipMapBias=-.35f;
                mask.Apply(true,true);
                masks.Add(atlas,mask); return mask;
            }
            finally {RenderTexture.active=old; RenderTexture.ReleaseTemporary(rt);}
        }
        public void Dispose() { foreach(var m in masks.Values) UnityEngine.Object.Destroy(m); masks.Clear(); }
    }
}
