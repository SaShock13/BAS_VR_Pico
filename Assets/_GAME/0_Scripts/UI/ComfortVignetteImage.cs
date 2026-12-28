using UnityEngine;
using UnityEngine.UI;

// The transparent aperture has no triangles, avoiding central-eye overdraw on standalone VR.
public sealed class ComfortVignetteImage : RawImage
{
    private float coverage = .1f;
    public void SetCoverage(float value)
    {
        value = Mathf.Clamp(value, .1f, .5f);
        if (Mathf.Approximately(coverage, value)) return;
        coverage = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        const int segments = 128;
        vh.Clear();
        var rect = GetPixelAdjustedRect();
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * (2 * Mathf.PI / segments);
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var inner = direction * (1 - coverage);
            var outer = direction / Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y));
            AddVertex(vh, rect, inner);
            AddVertex(vh, rect, outer);
            if (i == segments) continue;
            int index = i * 2;
            vh.AddTriangle(index, index + 1, index + 2);
            vh.AddTriangle(index + 1, index + 3, index + 2);
        }
    }

    private void AddVertex(VertexHelper vh, Rect rect, Vector2 point)
    {
        var uv = (point + Vector2.one) * .5f;
        vh.AddVert(new Vector3(rect.xMin + uv.x * rect.width, rect.yMin + uv.y * rect.height, 0), color, uv);
    }
}
