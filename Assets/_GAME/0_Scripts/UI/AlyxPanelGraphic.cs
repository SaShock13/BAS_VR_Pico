using UnityEngine;
using UnityEngine.UI;

// Direct world-space geometry: no capture camera or RenderTexture is needed.
// CurvedPanelMeshEffect can project the entire theme onto an exact screen contour.
[AddComponentMenu("UI/Alyx Panel Graphic")]
public sealed class AlyxPanelGraphic : MaskableGraphic
{
    [System.Serializable]
    public struct FrameBand
    {
        public Rect Bounds;
        public Color Tint;
    }

    [SerializeField] private FrameBand[] referenceBands = System.Array.Empty<FrameBand>();
    public void SetReferenceFrame(FrameBand[] bands) { referenceBands = bands; SetVerticesDirty(); }
    [SerializeField] private float headerHeight = 128f;
    public float HeaderHeight { get => headerHeight; set { headerHeight = value; SetVerticesDirty(); } }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        bool curvedContent = GetComponentInParent<TutorialPanelCurve>() != null;
        const int segments = 24;
        // A shallow bowed shell behind the flat, readable content.
        void Band(float left, float right, float bottom, float top, Color tint)
        {
            int start = mesh.currentVertCount;
            for (int i = 0; i <= segments; i++)
            {
                float x = Mathf.Lerp(left, right, i / (float)segments);
                float normalized = (x - rect.center.x) / Mathf.Max(1f, rect.width * .5f);
                float depth = 2f + (curvedContent ? 0f : 24f * normalized * normalized);
                mesh.AddVert(new Vector3(x, bottom, depth), tint * color, Vector2.zero);
                mesh.AddVert(new Vector3(x, top, depth), tint * color, Vector2.one);
                if (i == segments) continue;
                int a = start + i * 2;
                mesh.AddTriangle(a, a + 1, a + 2);
                mesh.AddTriangle(a + 2, a + 1, a + 3);
            }
        }
        if (referenceBands.Length > 0)
        {
            foreach (var band in referenceBands)
                Band(rect.center.x + band.Bounds.xMin * rect.width, rect.center.x + band.Bounds.xMax * rect.width,
                    rect.center.y + band.Bounds.yMin * rect.height, rect.center.y + band.Bounds.yMax * rect.height, band.Tint);
            return;
        }
        Band(rect.xMin, rect.xMax, rect.yMin, rect.yMax, AmberUiTheme.Surface);
        Band(rect.xMin + 22, rect.xMax - 22, rect.yMax - 13, rect.yMax - 5, AmberUiTheme.Gold);
        Band(rect.xMin + 22, rect.xMax - 22, rect.yMin + 14, rect.yMin + 16, AmberUiTheme.Muted);
        Band(rect.xMin + 30, rect.xMax - 30, rect.yMax - headerHeight, rect.yMax - headerHeight + 2,
            new Color(.631f, .471f, .216f, .647f));
        Band(rect.xMax - 8, rect.xMax - 5, rect.yMin + 28, rect.yMax - 28, AmberUiTheme.Muted);
    }
}
