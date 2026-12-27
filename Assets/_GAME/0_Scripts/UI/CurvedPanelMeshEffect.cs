using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Rebuild only when a Graphic changes. Split its triangles at the source screen's
// bends, preserving UVs/colors, then project onto exactly that contour.
public sealed class CurvedPanelMeshEffect : BaseMeshEffect
{
    private TutorialPanelCurve _curve;
    private readonly List<UIVertex> _input = new(256);
    private readonly List<UIVertex> _a = new(8), _b = new(8);

    protected override void OnEnable()
    {
        _curve = GetComponentInParent<TutorialPanelCurve>();
        base.OnEnable();
    }

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || _curve == null || _curve.SegmentCount == 0) return;
        _input.Clear(); mesh.GetUIVertexStream(_input); mesh.Clear();
        var toPanel = _curve.transform.worldToLocalMatrix * transform.localToWorldMatrix;
        var toLocal = toPanel.inverse;
        for (int i = 0; i < _input.Count; i += 3)
        {
            var first = _input[i]; var second = _input[i + 1]; var third = _input[i + 2];
            first.position = toPanel.MultiplyPoint3x4(first.position);
            second.position = toPanel.MultiplyPoint3x4(second.position);
            third.position = toPanel.MultiplyPoint3x4(third.position);
            float minX = Mathf.Min(first.position.x, Mathf.Min(second.position.x, third.position.x));
            float maxX = Mathf.Max(first.position.x, Mathf.Max(second.position.x, third.position.x));
            for (int segment = 0; segment < _curve.SegmentCount; segment++)
            {
                // Extend the outermost strips to include the grip/reset controls.
                float left = segment == 0 ? float.NegativeInfinity : _curve.Cut(segment);
                float right = segment == _curve.SegmentCount - 1 ? float.PositiveInfinity : _curve.Cut(segment + 1);
                if (right < minX || left > maxX) continue;
                _a.Clear(); _a.Add(first); _a.Add(second); _a.Add(third);
                Clip(_a, _b, left, true); Clip(_b, _a, right, false);
                if (_a.Count < 3) continue;
                int start = mesh.currentVertCount;
                foreach (var source in _a)
                {
                    var v = source;
                    var position = v.position;
                    position.z += _curve.Depth(position.x);
                    v.position = toLocal.MultiplyPoint3x4(position);
                    mesh.AddVert(v);
                }
                for (int j = 1; j < _a.Count - 1; j++) mesh.AddTriangle(start, start + j, start + j + 1);
            }
        }
    }

    private static void Clip(List<UIVertex> input, List<UIVertex> output, float cut, bool keepRight)
    {
        output.Clear();
        if (input.Count == 0) return;
        var previous = input[input.Count - 1];
        bool previousInside = keepRight ? previous.position.x >= cut : previous.position.x <= cut;
        foreach (var current in input)
        {
            bool inside = keepRight ? current.position.x >= cut : current.position.x <= cut;
            if (inside != previousInside)
            {
                float t = (cut - previous.position.x) / (current.position.x - previous.position.x);
                var v = previous;
                v.position = Vector3.LerpUnclamped(previous.position, current.position, t);
                v.uv0 = Vector4.LerpUnclamped(previous.uv0, current.uv0, t);
                v.uv1 = Vector4.LerpUnclamped(previous.uv1, current.uv1, t);
                v.color = Color32.Lerp(previous.color, current.color, t);
                output.Add(v);
            }
            if (inside) output.Add(current);
            previous = current; previousInside = inside;
        }
    }
}
