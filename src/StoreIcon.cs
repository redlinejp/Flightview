using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed partial class NativeStoreDisplay
    {
        private sealed class Icon
        {
            internal readonly Image Base, Fill;
            internal Vector2 Size { get { return frame.sizeDelta; } }
            private readonly RectTransform frame;
            private readonly Rect slot;
            private Sprite current;
            private bool miniature;
            private readonly bool noseUp;

            internal Icon(Transform holder, string name, Rect bounds, bool alignWeapon=true)
            {
                noseUp=alignWeapon;
                slot = bounds;
                frame = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
                frame.SetParent(holder, false);
                frame.anchorMin = frame.anchorMax = new Vector2(0, 1);
                frame.anchoredPosition = new Vector2(slot.center.x, -slot.center.y);
                Base = Layer("Outline");
                Fill = Layer("Fill");
                Base.type = Fill.type = Image.Type.Filled;
                frame.gameObject.SetActive(false);
            }

            private Image Layer(string name)
            {
                var img = CreateImage(frame, name);
                var r = img.rectTransform;
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = r.offsetMax = Vector2.zero;
                return img;
            }

            internal void AddOutline()
            {
                miniature = true;
                var outline = Fill.gameObject.AddComponent<Outline>();
                outline.effectDistance = new Vector2(.55f, -.55f);
                // Separate the pylon from the fuselage line it may lie over.
                outline.effectColor = new Color(0f, 0f, 0f, .82f);
            }

            internal void Position(Vector2 point)
            {
                frame.anchoredPosition = new Vector2(point.x, -point.y);
            }

            internal void FitWidth(float limit,Rect ink)
            {
                var size=current.rect.size;
                var bounds=slot.size;
                bounds.x=Mathf.Min(bounds.x,limit);
                if(size.x>size.y) bounds=new Vector2(bounds.y,bounds.x);
                frame.sizeDelta=size*Mathf.Min(bounds.x/Mathf.Max(1,size.x*ink.width),bounds.y/Mathf.Max(1,size.y*ink.height));
            }

            internal void IncludePylon(NativeStoreDisplay display, ref float left, ref float right)
            {
                if (!current || !frame.gameObject.activeSelf) return;
                bool turned = current.rect.width > current.rect.height;
                float width = turned ? frame.rect.height : frame.rect.width;
                float center = frame.anchoredPosition.x;
                const float stroke = .55f;
                if (center - width / 2 - stroke >= left && center + width / 2 + stroke <= right) return;
                Rect ink = display.VisibleBounds(current);
                float min = (turned ? ink.yMin : ink.xMin) - .5f;
                float max = (turned ? ink.yMax : ink.xMax) - .5f;
                bool mirrored = turned ? frame.localScale.y < 0 : frame.localScale.x < 0;
                left = Mathf.Min(left, center + width * (mirrored ? -max : min) - stroke);
                right = Mathf.Max(right, center + width * (mirrored ? -min : max) + stroke);
            }

            internal void Set(Sprite sprite, float amount, Color? tint = null, bool mirror = false, Sprite inside = null)
            {
                bool show = sprite;
                if (frame.gameObject.activeSelf != show) frame.gameObject.SetActive(show);
                if (!show) return;
                if (current != sprite)
                {
                    current = sprite;
                    Base.sprite = sprite;
                    Fill.sprite = inside ? inside : sprite;
                    Base.material=NativeInk.For(sprite);
                    Fill.material=NativeInk.For(Fill.sprite);
                    Vector2 size = Base.sprite.rect.size;
                    bool turn = noseUp && size.x > size.y;
                    Vector2 available = turn ? new Vector2(slot.height, slot.width) : slot.size;
                    frame.sizeDelta = size * Mathf.Min(available.x / size.x, available.y / size.y);
                    frame.localRotation = turn ? Quaternion.Euler(0, 0, -90) : Quaternion.identity;
                    Base.fillMethod = Fill.fillMethod = turn ? Image.FillMethod.Horizontal : Image.FillMethod.Vertical;
                    Fill.fillOrigin = turn ? 1 : 0;
                    Base.fillOrigin = 1 - Fill.fillOrigin;
                }
                // Reflect across the aircraft centerline while keeping the nose up.
                bool turned = noseUp && sprite.rect.width > sprite.rect.height;
                frame.localScale = mirror ? (turned ? new Vector3(1, -1, 1) : new Vector3(-1, 1, 1)) : Vector3.one;
                if(inside)
                {
                    // Preserve the light fill on the large pair. A pylon mark
                    // can be a single screen pixel wide, so its fill carries the ink.
                    Base.enabled=true;
                    Base.fillAmount=1;
                    Base.color=amount>0 ? tint ?? Green : Empty;
                    Fill.color=HudTheme.Opacity(tint ?? Green,miniature ? .94f : .20f);
                    Fill.fillAmount=Mathf.Clamp01(amount);
                    Fill.enabled=amount>0;
                    return;
                }
                Base.fillAmount = 1 - Mathf.Clamp01(amount);
                Base.enabled = amount < 1;
                Base.color = Empty;
                Fill.color = tint ?? Green;
                Fill.fillAmount = Mathf.Clamp01(amount);
                Fill.enabled = amount > 0;
            }
        }
    }
}
