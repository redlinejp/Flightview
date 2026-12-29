using UnityEngine;
using UnityEngine.UI;

namespace Flightview
{
// Only the HUD-only look-around cue belongs here. The game owns all sights.
internal sealed class SightCanvas
{
    private readonly RectTransform layout;
    private readonly GameObject root;
    private readonly ForwardCue forwardCue;

    internal SightCanvas(Transform host)
    {
        root = new GameObject("Flightview direction", typeof(RectTransform), typeof(Canvas));
        root.transform.SetParent(host, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -2;
        layout = (RectTransform) new GameObject("HUD coordinates", typeof(RectTransform)).transform;
        layout.SetParent(root.transform, false);
        layout.anchorMin = layout.anchorMax = Vector2.zero;
        layout.pivot = Vector2.up;
        layout.sizeDelta = new Vector2(1920, 1080);
        var cueObject = new GameObject("HUD-only nose direction", typeof(RectTransform), typeof(CanvasRenderer));
        forwardCue = cueObject.AddComponent<ForwardCue>();
        forwardCue.raycastTarget = false;
        forwardCue.rectTransform.SetParent(layout, false);
        forwardCue.rectTransform.anchorMin = forwardCue.rectTransform.anchorMax = Vector2.up;
        forwardCue.rectTransform.anchoredPosition = new Vector2(960, -672);
        forwardCue.rectTransform.sizeDelta = new Vector2(92, 92);
        cueObject.SetActive(false);
        root.SetActive(false);
    }

    internal void Show(bool visible)
    {
        if (root.activeSelf != visible)
            root.SetActive(visible);
    }

    internal void Begin(Rect viewport, float scale)
    {
        layout.anchoredPosition = viewport.center + new Vector2(-960, 540) * scale;
        layout.localScale = new Vector3(scale, scale, 1);
    }

    internal void UpdateForwardCue(bool hudOnly, Quaternion orientation)
    {
        forwardCue.SetPose(hudOnly, orientation);
    }

    internal void Dispose()
    {
        Object.Destroy(root);
    }
}

// Swept wings and a cut-in tail keep the nose legible when viewed obliquely.
internal sealed class ForwardCue : MaskableGraphic
{
    private static readonly Vector3[] Corners = {
        new Vector3(0, 0, 40), new Vector3(-20, 0, -25), new Vector3(0, 9, -4),
        new Vector3(20, 0, -25), new Vector3(0, -8, -4), new Vector3(0, 0, -12)
    };
    private static readonly int[] Faces = {
        0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1
    };
    private readonly Vector3[] rotated = new Vector3[Corners.Length];
    private Quaternion attitude;
    private float opacity;

    internal void SetPose(bool hudOnly, Quaternion orientation)
    {
        float angle = Vector3.Angle(Vector3.forward, orientation * Vector3.forward);
        bool visible = hudOnly && angle > 7f;
        if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        if (!visible) return;
        attitude = orientation;
        opacity = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(7, 18, angle));
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        for (int i = 0; i < Corners.Length; ++i) rotated[i] = attitude * Corners[i];
        for (int i = 0; i < Faces.Length; i += 3)
        {
            var a = rotated[Faces[i]];
            var b = rotated[Faces[i + 1]];
            var c = rotated[Faces[i + 2]];
            var normal = Vector3.Cross(b - a, c - a).normalized;
            if (normal.z >= 0) continue;
            float light = Mathf.Clamp(.68f + .31f * normal.y - .27f * normal.x - .12f * normal.z, .38f, 1);
            var tint = Color.Lerp(Color.black, HudTheme.Ink, light);
            tint.a = opacity;
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(a.x, a.y), tint, Vector2.zero);
            mesh.AddVert(new Vector2(b.x, b.y), tint, Vector2.zero);
            mesh.AddVert(new Vector2(c.x, c.y), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }
}
}
