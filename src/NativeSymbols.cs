using UnityEngine;

namespace Flightview
{
    internal sealed partial class FlightHudOverlay
    {
        private static Rect Fit(Texture2D texture,Rect slot)
        {
            float ratio=Mathf.Min(slot.width/texture.width,slot.height/texture.height);
            Vector2 size=new Vector2(texture.width,texture.height)*ratio;
            return new Rect(slot.center-size*.5f,size);
        }

        // Match the display sprite's content region and shape, including trimmed
        // sprites. No CPU readback or second game atlas for contact glyphs.
        private bool DrawNativeSymbol(UnityEngine.Sprite sprite,Vector2 point,float span,float angle,Color ink)
        {
            if(span<=0f || !NativeInk.CanShow(sprite))return false;
            var blend=NativeInk.For(sprite);
            Vector2 size=sprite.rect.size;
            if(size.x<=0f || size.y<=0f)return false;
            Vector4 padding=UnityEngine.Sprites.DataUtility.GetPadding(sprite);
            size-=new Vector2(padding.x+padding.z,padding.y+padding.w);
            if(size.x<=0f || size.y<=0f)return false;
            size*=span/Mathf.Max(size.x,size.y);
            Vector4 bounds=UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
            var uv=new Rect(bounds.x,bounds.y,bounds.z-bounds.x,bounds.w-bounds.y);
            if (Mathf.Abs(uv.width*uv.height)<1e-12f) return false;
            Rect rect=new Rect(point-size*.5f,size);
            var previous=GUI.matrix;
            var tint=GUI.color;
            try
            {
                if(Mathf.Abs(angle)>.01f)
                    GUI.matrix=previous*Matrix4x4.TRS(point,Quaternion.Euler(0,0,angle),Vector3.one)*
                        Matrix4x4.Translate(new Vector3(-point.x,-point.y,0));
                if(blend)
                {
                    GUI.color=Color.white;
                    // The intensity mask takes the material draw path. Give
                    // it exactly the same top-down projection as the GUI path.
                    var placement=GUI.matrix;
                    GUI.matrix=Matrix4x4.identity;
                    GL.PushMatrix();
                    try
                    {
                        GL.LoadPixelMatrix(0,Screen.width,Screen.height,0);
                        GL.MultMatrix(placement);
                        Graphics.DrawTexture(rect,sprite.texture,uv,0,0,0,0,ink,blend);
                    }
                    finally { GL.PopMatrix(); }
                }
                else
                {
                    GUI.color=ink;
                    GUI.DrawTextureWithTexCoords(rect,sprite.texture,uv);
                }
            }
            finally { GUI.color=tint;GUI.matrix=previous; }
            return true;
        }
    }
}
