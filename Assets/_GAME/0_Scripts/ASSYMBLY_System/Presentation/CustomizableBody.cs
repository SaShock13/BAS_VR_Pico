using UnityEngine;

[DisallowMultipleComponent]
public sealed class CustomizableBody : MonoBehaviour
{
    [SerializeField] private MeshFilter shell;
    [SerializeField] private Mesh sourceMesh;
    [SerializeField] private BoxCollider bodyCollider;
    [SerializeField] private BoxCollider[] bodyColliders = System.Array.Empty<BoxCollider>();
    private Bounds[] _colliderBounds;
    private bool[] _colliderHasVertices;
    private Mesh _instance;
    private Vector3[] _originalVertices, _originalNormals, _vertices, _normals;
    private Vector4[] _originalTangents, _tangents;
    private BodyCustomizationState _shape = BodyCustomizationState.Default;
    private DronePartView _view;

    public Bounds SourceBounds => sourceMesh.bounds;
    public Bounds CurrentBounds => _instance != null ? _instance.bounds : sourceMesh.bounds;
    public MeshFilter Shell => shell;
    public Mesh SourceMesh => sourceMesh;

    internal bool OwnsRuntimeMesh(Mesh mesh) => _instance != null && mesh == _instance;

    public void SetOwner(DronePartView view) => _view = view;

    public void ApplyShape(BodyCustomizationState state)
    {
        if (!state.IsFinite || _shape.SameShape(state)) return;
        EnsureInstance();
        var bounds = sourceMesh.bounds;
        float midpoint = BodyShapeMath.LongitudinalIntegral(.5f, state);
        for (int i = 0; i < _vertices.Length; i++)
        {
            _vertices[i] = BodyShapeMath.Deform(_originalVertices[i], bounds, state, midpoint, out var scale, out var shear);
            var n = BodyShapeMath.TransformNormal(_originalNormals[i], scale, shear);
            _normals[i] = n;
            if (_tangents.Length == _vertices.Length)
            {
                var original = _originalTangents[i];
                var tangent = new Vector3(scale.x * original.x + shear.x * original.z,
                    scale.y * original.y + shear.y * original.z, scale.z * original.z);
                tangent = (tangent - n * Vector3.Dot(n, tangent)).normalized;
                _tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, original.w);
            }
        }
        _instance.SetVertices(_vertices); _instance.SetNormals(_normals);
        if (_tangents.Length == _vertices.Length) _instance.SetTangents(_tangents);
        _instance.RecalculateBounds();
        _shape = state;
    }

    private void EnsureInstance()
    {
        if (_instance != null) return;
        if (_originalVertices == null) _originalVertices = sourceMesh.vertices;
        _originalNormals = sourceMesh.normals;
        _originalTangents = sourceMesh.tangents;
        _vertices = new Vector3[_originalVertices.Length]; _normals = new Vector3[_originalNormals.Length];
        _tangents = new Vector4[_originalTangents.Length];
        _instance = Instantiate(sourceMesh); _instance.name = sourceMesh.name + " (instance)"; _instance.MarkDynamic();
        shell.sharedMesh = _instance;
        // Existing outlines share the same mesh; redirect them once when the first edit occurs.
        var filters = GetComponentsInChildren<MeshFilter>(true);
        foreach (var filter in filters)
            if (filter != shell && filter.sharedMesh == sourceMesh && filter.GetComponentInParent<CustomizableBody>() == this)
                filter.sharedMesh = _instance;
    }

    public void CommitGeometry()
    {
        if (bodyCollider != null) { bodyCollider.center = CurrentBounds.center; bodyCollider.size = CurrentBounds.size; }
        if (bodyColliders != null && bodyColliders.Length > 0) UpdateColliders();
        if (_view != null) _view.RefreshGeometryBounds();
    }

    private void UpdateColliders()
    {
        if (bodyCollider != null) bodyCollider.enabled = false;
        if (_originalVertices == null) _originalVertices = sourceMesh.vertices;
        int count = bodyColliders.Length;
        if (_colliderBounds == null || _colliderBounds.Length != count)
        {
            _colliderBounds = new Bounds[count]; _colliderHasVertices = new bool[count];
        }
        for (int i = 0; i < count; i++) _colliderHasVertices[i] = false;
        var vertices = _instance != null ? _vertices : _originalVertices;
        var bounds = sourceMesh.bounds;
        float factor = count / Mathf.Max(.0001f, bounds.size.z);
        for (int i = 0; i < vertices.Length; i++)
        {
            // Use reference-z groups: the mesh was sliced at these same planes before
            // deformation. Shared boundary vertices keep adjacent collider sections joined.
            float section = (_originalVertices[i].z - bounds.min.z) * factor;
            int index = Mathf.Clamp(Mathf.FloorToInt(section), 0, count - 1);
            Encapsulate(index, vertices[i]);
            int boundary = Mathf.RoundToInt(section);
            if (boundary > 0 && boundary < count && Mathf.Abs(section - boundary) < .0001f)
            {
                Encapsulate(boundary - 1, vertices[i]); Encapsulate(boundary, vertices[i]);
            }
        }
        for (int i = 0; i < count; i++)
        {
            var collider = bodyColliders[i];
            if (collider == null) continue;
            collider.enabled = _colliderHasVertices[i];
            if (!collider.enabled) continue;
            collider.center = _colliderBounds[i].center;
            collider.size = Vector3.Max(_colliderBounds[i].size, Vector3.one * .0005f);
        }
    }

    private void Encapsulate(int section, Vector3 vertex)
    {
        if (_colliderHasVertices[section]) _colliderBounds[section].Encapsulate(vertex);
        else { _colliderBounds[section] = new Bounds(vertex, Vector3.zero); _colliderHasVertices[section] = true; }
    }

    public Vector3 RegionCenter(BodyEditRegion region)
    {
        var bounds = SourceBounds;
        var point = bounds.center;
        if (region != BodyEditRegion.Whole)
            point.z = Mathf.Lerp(bounds.min.z, bounds.max.z, region == BodyEditRegion.Nose ? .85f : region == BodyEditRegion.Tail ? .15f : .5f);
        return BodyShapeMath.Deform(point, bounds, _shape, out _, out _);
    }

    private void OnDestroy()
    {
        if (_instance == null) return;
        if (Application.isPlaying) Destroy(_instance); else DestroyImmediate(_instance);
    }
}
