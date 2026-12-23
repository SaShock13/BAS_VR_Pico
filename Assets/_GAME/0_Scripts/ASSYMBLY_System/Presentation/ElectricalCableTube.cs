using System;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
internal sealed class ElectricalCableTube : MonoBehaviour
{
    private const int Sides = 8;
    private const float Radius = .00095f;
    private static readonly Vector2[] Ring = CreateRing();

    private Vector3[] _points = Array.Empty<Vector3>();
    private Vector3[] _vertices = Array.Empty<Vector3>();
    private Vector3[] _normals = Array.Empty<Vector3>();
    private Mesh _mesh;
    private MeshRenderer _renderer;
    private bool _dirty;
    public int PointCount { get; private set; }

    public void Initialize(Material material, bool dynamic)
    {
        _mesh = new Mesh { name = "Electrical cable" };
        if (dynamic) _mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = _mesh;
        _renderer = GetComponent<MeshRenderer>();
        _renderer.sharedMaterial = material;
        _renderer.shadowCastingMode = ShadowCastingMode.Off;
        _renderer.receiveShadows = false;
        _renderer.lightProbeUsage = LightProbeUsage.Off;
        _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        _renderer.enabled = false;
    }

    public void SetPointCount(int count)
    {
        if (PointCount == count) return;
        PointCount = count;
        if (_points.Length < count) Array.Resize(ref _points, count);
        _dirty = true;
    }

    public void SetPoint(int index, Vector3 position)
    {
        if (_points[index] == position) return;
        _points[index] = position;
        _dirty = true;
    }

    public void SetCurve(Vector3 start, Vector3 end, Vector3 offset, int count)
    {
        SetPointCount(count);
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / (count - 1);
            SetPoint(i, Vector3.Lerp(start, end, t) + offset * (4f * t * (1f - t)));
        }
    }

    public void Draw(bool force = false)
    {
        if (PointCount < 2)
        {
            Hide();
            return;
        }

        _renderer.enabled = true;
        if (!_dirty && !force) return;
        _dirty = false;
        int ringVertices = PointCount * Sides;
        int vertexCount = ringVertices + 2;
        bool newTopology = _vertices.Length != vertexCount;
        if (newTopology)
        {
            _vertices = new Vector3[vertexCount];
            _normals = new Vector3[vertexCount];
            _mesh.Clear();
        }

        var toLocal = transform.worldToLocalMatrix;
        var normalToLocal = transform.localToWorldMatrix.transpose;
        var normalAxis = Vector3.zero;
        var tangent = Vector3.forward;
        for (int ring = 0; ring < PointCount; ring++)
        {
            var nextTangent = GetTangent(ring);
            if (nextTangent.sqrMagnitude > .5f) tangent = nextTangent;
            normalAxis = Vector3.ProjectOnPlane(normalAxis, tangent).normalized;
            if (normalAxis.sqrMagnitude < .5f)
                normalAxis = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < .9f ? Vector3.up : Vector3.right).normalized;
            var across = Vector3.Cross(tangent, normalAxis);
            var center = _points[ring];
            for (int side = 0; side < Sides; side++)
            {
                var radial = normalAxis * Ring[side].x + across * Ring[side].y;
                int at = ring * Sides + side;
                _vertices[at] = toLocal.MultiplyPoint3x4(center + radial * Radius);
                _normals[at] = normalToLocal.MultiplyVector(radial).normalized;
            }
        }

        _vertices[ringVertices] = toLocal.MultiplyPoint3x4(_points[0]);
        _vertices[ringVertices + 1] = toLocal.MultiplyPoint3x4(_points[PointCount - 1]);
        _normals[ringVertices] = normalToLocal.MultiplyVector(-GetTangent(0)).normalized;
        _normals[ringVertices + 1] = normalToLocal.MultiplyVector(tangent).normalized;
        _mesh.vertices = _vertices;
        _mesh.normals = _normals;
        if (newTopology) _mesh.triangles = CreateTriangles(PointCount);
        _mesh.RecalculateBounds();
    }

    public void Hide() => _renderer.enabled = false;

    private Vector3 GetTangent(int index)
    {
        var before = index > 0 ? (_points[index] - _points[index - 1]).normalized : Vector3.zero;
        var after = index + 1 < PointCount ? (_points[index + 1] - _points[index]).normalized : Vector3.zero;
        var tangent = (before + after).normalized;
        return tangent.sqrMagnitude > .5f ? tangent : after;
    }

    private static Vector2[] CreateRing()
    {
        var offsets = new Vector2[Sides];
        for (int i = 0; i < Sides; i++)
        {
            float angle = 2f * Mathf.PI * i / Sides;
            offsets[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return offsets;
    }

    private static int[] CreateTriangles(int rings)
    {
        int segments = rings - 1;
        int cap = rings * Sides;
        var indices = new int[rings * Sides * 6];
        int index = 0;
        for (int ring = 0; ring < segments; ring++)
        for (int i = 0; i < Sides; i++)
        {
            int a = ring * Sides + i;
            int b = ring * Sides + (i + 1) % Sides;
            int c = a + Sides;
            int d = b + Sides;
            indices[index++] = a;
            indices[index++] = b;
            indices[index++] = c;
            indices[index++] = b;
            indices[index++] = d;
            indices[index++] = c;
        }
        for (int i = 0; i < Sides; i++)
        {
            int next = (i + 1) % Sides;
            indices[index++] = cap;
            indices[index++] = next;
            indices[index++] = i;
            indices[index++] = cap + 1;
            indices[index++] = segments * Sides + i;
            indices[index++] = segments * Sides + next;
        }
        return indices;
    }

    private void OnDestroy()
    {
        if (_mesh != null) Destroy(_mesh);
    }
}
