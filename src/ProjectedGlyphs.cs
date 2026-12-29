using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Flightview
{
    // The game generally keeps only a GPU copy of these meshes. Draw their
    // shared submeshes into a private top view once. Never clone a live unit,
    // enable a renderer, instantiate its materials or add an in-game camera.
    internal sealed partial class StoreGlyphs
    {
        private enum ModelUse { Aircraft, Equipment, IntegralGun }
        private sealed class Projection
        {
            internal Sprite Edge;
            internal Bounds Footprint;
        }
        private struct Part
        {
            internal Mesh Mesh;
            internal Matrix4x4 Local;
            internal float Value;
        }
        private readonly Dictionary<GameObject,Projection> aircraftModels = new Dictionary<GameObject,Projection>();
        private readonly Dictionary<GameObject,Projection> storeModels = new Dictionary<GameObject,Projection>();
        private readonly Dictionary<GameObject,Projection> integralModels = new Dictionary<GameObject,Projection>();
        private Material lineMaterial;
        private bool noProjection;
        private bool warned;

        internal Sprite FromAircraft(GameObject prefab, string key, ref Bounds frame)
        {
            var p = Project(prefab, ModelUse.Aircraft, aircraftModels);
            if (p == null || !p.Edge) return Aircraft(key,frame);
            // Mount, damage and art anchors all use this same local-space box.
            frame = p.Footprint;
            return p.Edge;
        }

        internal Sprite FromStore(WeaponInfo info, GameObject mount, GameObject plane)
        {
            if (!info || info.hideInDisplay) return null;
            if (NativeInk.CanShow(info.weaponIcon)) return info.weaponIcon;
            var p = Project(info.weaponPrefab, ModelUse.Equipment, storeModels);
            if (p == null && mount != info.weaponPrefab)
                p = Project(mount, ModelUse.Equipment, storeModels);
            if (p == null && info.gun)
                p = Project(plane, ModelUse.IntegralGun, integralModels);
            return p != null && p.Edge ? p.Edge : Weapon(info);
        }

        private Projection Project(GameObject prefab, ModelUse kind, Dictionary<GameObject,Projection> cache)
        {
            if (!prefab || noProjection) return null;
            Projection glyph;
            if (cache.TryGetValue(prefab,out glyph)) return glyph;
            glyph = null;
            try
            {
                if (!lineMaterial)
                {
                    var shader = Shader.Find("Hidden/Internal-Colored");
                    if (!shader || !shader.isSupported) { noProjection = true; return null; }
                    lineMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    lineMaterial.SetInt("_SrcBlend",(int)BlendMode.One);
                    lineMaterial.SetInt("_DstBlend",(int)BlendMode.Zero);
                    lineMaterial.SetInt("_Cull",(int)CullMode.Off);
                    lineMaterial.SetInt("_ZWrite",1);
                    lineMaterial.SetInt("_ZTest",(int)CompareFunction.LessEqual);
                }
                glyph = DrawProjection(prefab,kind);
            }
            catch (Exception ex)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("Flightview could not draw "+prefab.name+" in the stores panel. Using a fallback. "+ex.Message);
                }
            }
            cache[prefab]=glyph;
            return glyph;
        }

        private static bool VisibleOnModel(MeshRenderer r,Transform root)
        {
            if (!r || !r.enabled || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly) return false;
            for (var t=r.transform;t && t!=root;t=t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        private static bool BodyMaterial(string name)
        {
            return name.EndsWith("_skin",StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith("_glass",StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith("_blade",StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith("_rotor",StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith("_prop",StringComparison.OrdinalIgnoreCase);
        }

        // Distinguish only major panel breaks. Small fasteners, LOD duplicates
        // and the full wireframe would turn into noise at handheld resolution.
        private static float PartTone(string name, string material)
        {
            if (Contains(material,"glass")) return .98f;
            if (Contains(name,"wing") || Contains(name,"canard") || Contains(name,"stabil")) return .25f;
            if (Contains(name,"engine") || Contains(name,"intake") || Contains(name,"nacelle") ||
                Contains(name,"exhaust") || Contains(name,"nozzle")) return .77f;
            if (Contains(name,"rudder") || Contains(name,"flap") || Contains(name,"aileron") ||
                Contains(name,"rotor") || Contains(name,"elevator")) return .88f;
            return .52f;
        }

        private Projection DrawProjection(GameObject prefab, ModelUse kind)
        {
            bool air = kind==ModelUse.Aircraft;
            var pieces = new List<Part>(air ? 96 : 8);
            var bounds = new Bounds();
            var root = prefab.transform;
            var inverse = root.worldToLocalMatrix;
            foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=f.sharedMesh;
                if (!mesh || mesh.vertexCount<3) continue;
                var r=f.GetComponent<MeshRenderer>();
                // A hidden round can still have a complete mesh on the
                // prefab root. Leave disabled child effects and covers out.
                if (!VisibleOnModel(r,root) &&
                    !(kind==ModelUse.Equipment && r && f.transform==root && !r.enabled)) continue;
                string name=mesh.name, material=r.sharedMaterial ? r.sharedMaterial.name : "";
                if (Contains(name,"colmesh") || material=="LOD" || Contains(material,"particle") ||
                    Contains(material,"exhaust_glow")) continue;
                if (air && !BodyMaterial(material)) continue;
                if (kind==ModelUse.IntegralGun)
                {
                    // The Cricket's two wing mounts share the same built-in mesh.
                    // Draw a single example on each side and on each pylon.
                    if (name.EndsWith("_mg_LOD0",StringComparison.OrdinalIgnoreCase))
                    {
                        if (pieces.Count > 0) continue;
                    }
                    else if (!(name.EndsWith("_gun",StringComparison.OrdinalIgnoreCase) || Contains(name,"gun_muzzle") ||
                               name.EndsWith("_turret",StringComparison.OrdinalIgnoreCase))) continue;
                }
                var relative=inverse*f.transform.localToWorldMatrix;
                var box=mesh.bounds;
                for (int i=0;i<8;i++)
                {
                    var point=relative.MultiplyPoint3x4(new Vector3((i&1)==0 ? box.min.x : box.max.x,
                        (i&2)==0 ? box.min.y : box.max.y,(i&4)==0 ? box.min.z : box.max.z));
                    if (pieces.Count==0 && i==0) bounds=new Bounds(point,Vector3.zero);
                    else bounds.Encapsulate(point);
                }
                pieces.Add(new Part { Mesh=mesh,Local=relative,Value=air ? PartTone(name,material) : 1f });
            }
            if (pieces.Count==0 || !(bounds.size.x>.001f && bounds.size.z>.001f)) return null;
            // Leave a guard band for anti-aliased edges. Geometry is uniformly
            // scaled, including very long stores. Forward (+Z) always points up.
            int limit=air ? 256 : 192;
            float unit=Mathf.Max(bounds.size.x,bounds.size.z)/(limit-12);
            int w=Math.Max(16,Mathf.CeilToInt(bounds.size.x/unit)+12);
            int h=Math.Max(16,Mathf.CeilToInt(bounds.size.z/unit)+12);
            if (!air) h=Math.Max(h,w);
            var center=bounds.center;
            float width=w*unit,height=h*unit;
            var screen=new Matrix4x4();
            screen.m00=1f/width;  screen.m03=.5f-center.x/width;
            screen.m12=1f/height; screen.m13=.5f-center.z/height;
            screen.m21=1f/Mathf.Max(.01f,bounds.size.y);screen.m23=-2f-center.y*screen.m21;
            screen.m33=1f;
            var pixels=CaptureMask(pieces,screen,w,h);
            if (pixels==null) return null;
            var result=Contour(pixels,w,h,air,prefab.name);
            if(result!=null)result.Footprint=new Bounds(center,new Vector3(width,bounds.size.y,height));
            return result;
        }

        private Color32[] CaptureMask(List<Part> pieces,Matrix4x4 screen,int w,int h)
        {
            var oldTarget=RenderTexture.active;
            bool oldSRGB=GL.sRGBWrite;
            var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            Texture2D readback=null;
            GL.PushMatrix();
            try
            {
                RenderTexture.active=target;
                GL.sRGBWrite=false;
                // Vertex alpha is paint data on several aircraft (including
                // flying wings), not coverage. Reserve the blue channel: clear
                // to one, force zero for every fragment, ignore vertex alpha.
                GL.Clear(true,true,new Color(0f,0f,1f,0f));
                GL.modelview=Matrix4x4.identity;
                GL.LoadProjectionMatrix(Matrix4x4.Ortho(0,1,0,1,.01f,10f));
                foreach(var part in pieces)
                {
                    lineMaterial.SetColor("_Color",new Color(part.Value,1,0,1));
                    if(!lineMaterial.SetPass(0)) return null;
                    for(int i=0;i<part.Mesh.subMeshCount;i++)
                        Graphics.DrawMeshNow(part.Mesh,screen*part.Local,i);
                }
                readback=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
                readback.ReadPixels(new Rect(0,0,w,h),0,0,false);
                return readback.GetPixels32();
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active=oldTarget;
                GL.sRGBWrite=oldSRGB;
                RenderTexture.ReleaseTemporary(target);
                if(readback)UnityEngine.Object.Destroy(readback);
            }
        }

        private Projection Contour(Color32[] mask,int w,int h,bool air,string name)
        {
            int left=w,bottom=h,right=0,top=0,count=0;
            var line=new Color32[mask.Length];
            var fill=air ? null : new Color32[mask.Length];
            // Straight alpha. Even transparent texels need white RGB, otherwise
            // the lower mip levels multiply the HUD tint by the coverage twice.
            Color32 blank=new Color32(255,255,255,0);
            for(int i=0;i<line.Length;++i)
            {
                line[i]=blank;
                if(fill!=null) fill[i]=blank;
            }
            for(int y=2;y<h-2;y++)
            for(int x=2;x<w-2;x++)
            {
                int i=y*w+x;
                bool inside=mask[i].b<128;
                if(inside)
                {
                    ++count;
                    if(fill!=null)fill[i]=new Color32(255,255,255,255);
                }
                // Two source pixels on each side of the profile, roughly one
                // screen pixel at handheld size. Do not shrink slender stores.
                bool edge=(mask[i-2].b<128)!=inside || (mask[i+2].b<128)!=inside ||
                    (mask[i-2*w].b<128)!=inside || (mask[i+2*w].b<128)!=inside ||
                    (mask[i-w-1].b<128)!=inside || (mask[i+w+1].b<128)!=inside ||
                    (mask[i-w+1].b<128)!=inside || (mask[i+w-1].b<128)!=inside;
                if(!inside && !edge)continue;
                int value=255;
                if(!edge)
                {
                    if(!air)continue;
                    int v=mask[i].r;
                    bool seam=Math.Abs(mask[i+1].r-v)>42 || Math.Abs(mask[i-1].r-v)>42 ||
                        Math.Abs(mask[i+w].r-v)>42 || Math.Abs(mask[i-w].r-v)>42;
                    value=seam ? 185 : v>235 ? 88 : 42;
                }
                line[i]=new Color32(255,255,255,(byte)value);
                if(x<left)left=x;if(x+1>right)right=x+1;
                if(y<bottom)bottom=y;if(y+1>top)top=y+1;
            }
            if(count<24 || right-left<5 || top-bottom<5)return null;
            // Feather the final contour by a fraction of a source texel.
            // A separate alpha buffer prevents directional smearing.
            var sourceAlpha=new byte[line.Length];
            for(int i=0;i<line.Length;i++)sourceAlpha[i]=line[i].a;
            for(int y=1;y<h-1;y++)
            for(int x=1;x<w-1;x++)
            {
                int i=y*w+x;
                line[i].a=(byte)((4*sourceAlpha[i]+sourceAlpha[i-1]+sourceAlpha[i+1]+sourceAlpha[i-w]+sourceAlpha[i+w]+4)/8);
            }
            Rect ink=Rect.MinMaxRect((float)(left-1)/w,(float)(bottom-1)/h,(float)(right+1)/w,(float)(top+1)/h);
            if(air && (ink.width<.8f || ink.height<.8f || count*14<w*h))return null;
            string label="Flightview model "+(air ? "airframe " : "store ")+name;
            Sprite outline=CreateLayer(label,w,h,line,ink);
            if(fill!=null)interiors[outline]=CreateLayer(label+" inside",w,h,fill,ink);
            return new Projection { Edge=outline };
        }

        private Sprite CreateLayer(string label,int w,int h,Color32[] pixels,Rect ink)
        {
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,true);
            texture.name=label;
            texture.hideFlags=HideFlags.HideAndDontSave;
            texture.wrapMode=TextureWrapMode.Clamp;
            texture.filterMode=FilterMode.Trilinear;
            texture.mipMapBias=-.2f;
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            var sprite=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
            sprite.name=label;
            sprite.hideFlags=HideFlags.HideAndDontSave;
            inkBounds.Add(sprite,ink);
            return sprite;
        }

        partial void ReleaseModels()
        {
            if(lineMaterial)UnityEngine.Object.Destroy(lineMaterial);
            aircraftModels.Clear();
            storeModels.Clear();
            integralModels.Clear();
        }
    }
}
