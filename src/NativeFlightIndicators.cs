using System.Reflection;
using System.Collections.Generic;
using TMPro;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
    internal sealed class NativeFlightIndicators
    {
        private static Aircraft nozzleOwner;
        private static NozzleGauge nozzleSource;
        private static Aircraft fanOwner;
        private static CustomAxis1Gauge fanSource;
        private CustomAxis1Gauge fan;
        private Image fanPositive, fanNegative;
        private static readonly FieldInfo PositiveBar = AccessTools.Field(typeof(CustomAxis1Gauge), "positiveBar");
        private static readonly FieldInfo NegativeBar = AccessTools.Field(typeof(CustomAxis1Gauge), "negativeBar");

        [HarmonyPatch(typeof(CustomAxis1Gauge), "Initialize")]
        private static class FanBinding
        {
            private static void Postfix(CustomAxis1Gauge __instance, Aircraft __0)
            {
                if (!IsFlightHud(__instance.transform)) return;
                foreach (var image in __instance.GetComponentsInChildren<Image>(true))
                    if (image.sprite && image.sprite.name == "fanGauge")
                    {
                        fanOwner = __0;
                        fanSource = __instance;
                        break;
                    }
            }
        }
        // A modeled cockpit can have its own live copy of the same nozzle caption.
        private sealed class NativeCaption
        {
            internal Aircraft Plane;
            internal TMP_Text Label;
            internal int SavedLimit;
            internal bool Hidden;
        }
        private static readonly List<NativeCaption> nativeCaptions = new List<NativeCaption>();

        internal static void ShowOverlayCaption(Aircraft plane)
        {
            for (int i = nativeCaptions.Count - 1; i >= 0; --i)
            {
                var entry = nativeCaptions[i];
                if (!entry.Label) { nativeCaptions.RemoveAt(i); continue; }
                bool hide = plane && entry.Plane == plane;
                if (entry.Hidden == hide) continue;
                if (hide) entry.SavedLimit = entry.Label.maxVisibleCharacters;
                entry.Label.maxVisibleCharacters = hide ? 0 : entry.SavedLimit;
                entry.Hidden = hide;
            }
        }

        private static readonly FieldInfo GaugeLabel = AccessTools.Field(typeof(NozzleGauge), "label");
        private static readonly FieldInfo GaugeImages = AccessTools.Field(typeof(NozzleGauge), "fadeImages");
        private static readonly FieldInfo GaugeAlphas = AccessTools.Field(typeof(NozzleGauge), "imageAlphas");
        private static readonly FieldInfo NozzleSystem = AccessTools.Field(typeof(NozzleGauge), "system");

        private static bool IsFlightHud(Transform t)
        {
            for (; t; t = t.parent) if (t.name == "HUDCenter") return true;
            return false;
        }

        [HarmonyPatch(typeof(NozzleGauge), "Initialize")]
        private static class NozzleBinding
        {
            private static void Postfix(NozzleGauge __instance, Aircraft __0)
            {
                if (IsFlightHud(__instance.transform)) { nozzleSource = __instance; nozzleOwner = __0; return; }
                if (__instance.name == "Flightview nozzle gauge") return;
                var label = (TMP_Text)GaugeLabel.GetValue(__instance);
                if (!label) return;
                foreach (var entry in nativeCaptions)
                    if (entry.Label == label) { entry.Plane = __0; return; }
                nativeCaptions.Add(new NativeCaption { Plane = __0, Label = label });
            }
        }

        private NozzleGauge nozzle, boundNozzle;
        private TMP_Text nozzleLabel;
        private readonly Dictionary<string, Sprite> symbols = new Dictionary<string, Sprite>();

        private Sprite Symbol(FlightData data, string name)
        {
            Sprite sprite;
            if (!symbols.TryGetValue(name, out sprite))
            {
                Texture2D art = data.Texture(name);
                sprite = Sprite.Create(art, new Rect(0, 0, art.width, art.height), Vector2.one * .5f, 100f);
                sprite.name = art.name;
                symbols.Add(name, sprite);
            }
            return sprite;
        }

        internal void Dispose()
        {
            ShowOverlayCaption(null);
            foreach (var sprite in symbols.Values) Object.Destroy(sprite);
            symbols.Clear();
        }

        internal bool NozzleCaption(RectTransform host, out string caption, out Vector2 point, out float alpha)
        {
            caption = null; point = Vector2.zero; alpha = 0;
            if (!host || !nozzle || !boundNozzle || !nozzleLabel || !nozzleLabel.isActiveAndEnabled || !nozzle.gameObject.activeInHierarchy) return false;
            alpha = nozzleLabel.color.a * .92f;
            if (alpha <= .01f) return false;
            nozzleLabel.rectTransform.GetWorldCorners(corners);
            var top = host.InverseTransformPoint(corners[1]);
            point = new Vector2(top.x, -top.y);
            caption = nozzleLabel.text;
            return !string.IsNullOrEmpty(caption);
        }
        private readonly Vector3[] corners = new Vector3[4];

        // HUDCenter moves with the stock camera. Keep only the authored position inside it.
        private void PlaceAtHudOffset(RectTransform source, RectTransform copy)
        {
            Transform center = source;
            while (center.name != "HUDCenter") center = center.parent;
            source.GetWorldCorners(corners);
            var bottomLeft = center.InverseTransformPoint(corners[0]);
            var right = center.InverseTransformPoint(corners[3]) - bottomLeft;
            var up = center.InverseTransformPoint(corners[1]) - bottomLeft;
            copy.anchorMin = copy.anchorMax = new Vector2(.5f, .5f);
            copy.pivot = source.pivot;
            copy.sizeDelta = source.rect.size;
            copy.anchoredPosition = bottomLeft + right * source.pivot.x + up * source.pivot.y;
            copy.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg);
            float fit = Mathf.Min(right.magnitude / Mathf.Max(1, source.rect.width),
                up.magnitude / Mathf.Max(1, source.rect.height));
            copy.localScale = new Vector3(fit, fit, 1);
        }

        internal bool FanReading(out float forward,out float reverse)
        {
            forward=reverse=0;
            if(!fan || !fanPositive || !fanNegative) return false;
            forward=Mathf.Clamp01(fanPositive.fillAmount);
            reverse=Mathf.Clamp01(fanNegative.fillAmount);
            return true;
        }

        private void UpdateFan(Aircraft plane)
        {
            var source=fanOwner==plane ? fanSource : null;
            if(source!=fan) {
                fan=source;
                fanPositive=source ? (Image)PositiveBar.GetValue(source) : null;
                fanNegative=source ? (Image)NegativeBar.GetValue(source) : null;
            }
            if(fan) fan.Refresh();
        }
        internal void Update(Aircraft plane, RectTransform host, Color green, FlightData data)
        {
            bool usePhysical=PhysicalLayer.PhysicalMode;
            if(!usePhysical)UpdateFan(plane);
            var gauge = !usePhysical && nozzleOwner == plane && nozzleSource ? nozzleSource : null;
            if (!ReferenceEquals(gauge, boundNozzle))
            {
                if (nozzle) { nozzle.gameObject.SetActive(false); Object.Destroy(nozzle.gameObject); }
                nozzle=null; nozzleLabel=null;
                boundNozzle = gauge;
                if (gauge && NozzleSystem.GetValue(gauge) != null)
                {
                    nozzle = Object.Instantiate(gauge, host, false);
                    nozzle.name = "Flightview nozzle gauge";
                    var needle = AccessTools.Field(typeof(NozzleGauge), "nozzleIcon").GetValue(nozzle) as Transform;
                    foreach (var image in nozzle.GetComponentsInChildren<Image>(true))
                    {
                        string name = image.transform == nozzle.transform ? "nozzleFrame" :
                            needle && (image.transform == needle || image.transform.IsChildOf(needle)) ? "nozzleNeedle" : "nozzleCommand";
                        image.overrideSprite = null;
                        image.sprite = Symbol(data, name);
                        image.material = null;
                        image.preserveAspect = true;
                        image.color = new Color(green.r, green.g, green.b, image.color.a * .92f);
                        image.raycastTarget = false;
                    }
                    nozzleLabel = (TMP_Text)GaugeLabel.GetValue(nozzle);
                    // FadeIn re-enables the TMP component. Keep glyphs hidden through every fade cycle.
                    nozzleLabel.maxVisibleCharacters = 0;
                    // Native Initialize captures the current alpha as its maximum. The source gauge
                    // may already have faded out when the player enters the HUD.
                    var originalAlphas = (float[])GaugeAlphas.GetValue(gauge);
                    var fadeImages = (Image[])GaugeImages.GetValue(nozzle);
                    for (int i = 0; i < fadeImages.Length; ++i)
                    {
                        var color = fadeImages[i].color;
                        color.a = originalAlphas[i] * (fadeImages[i].transform == nozzle.transform ? .76f : .92f);
                        fadeImages[i].color = color;
                    }
                    PlaceAtHudOffset((RectTransform)gauge.transform, (RectTransform)nozzle.transform);
                    nozzle.Initialize(plane);
                    nozzle.gameObject.SetActive(true);
                }
            }
            if (gauge && nozzle)
            {
                nozzle.Refresh();
            }
            if(!usePhysical) ShowOverlayCaption(gauge && nozzle && nozzleLabel && nozzleLabel.isActiveAndEnabled && nozzleLabel.color.a > .011f ? plane : null);
        }
    }
}
