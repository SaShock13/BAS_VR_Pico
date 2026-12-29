using UnityEngine;
using UnityEngine.UI;

// A small vector ring; geometry changes only during a hold, with no textures or materials.
public sealed class TutorialHoldProgress : MaskableGraphic
{
    private float _progress;
    public float Progress => _progress;
    public void SetProgress(float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Approximately(_progress, value)) return;
        _progress = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        float outer = Mathf.Min(rect.width, rect.height) * .48f;
        float inner = outer * .72f;
        const int segments = 32;
        for (int i = 0; i < segments; i++)
        {
            AddSegment(i / (float)segments, (i + 1f) / segments, new Color(color.r, color.g, color.b, color.a * .2f));
            float end = Mathf.Min(_progress, (i + 1f) / segments);
            if (end > i / (float)segments) AddSegment(i / (float)segments, end, color);
        }

        void AddSegment(float start, float end, Color tint)
        {
            float a = (90f - start * 360f) * Mathf.Deg2Rad;
            float b = (90f - end * 360f) * Mathf.Deg2Rad;
            var da = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var db = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
            int index = mesh.currentVertCount;
            mesh.AddVert(rect.center + da * inner, tint, Vector2.zero);
            mesh.AddVert(rect.center + da * outer, tint, Vector2.zero);
            mesh.AddVert(rect.center + db * outer, tint, Vector2.zero);
            mesh.AddVert(rect.center + db * inner, tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
