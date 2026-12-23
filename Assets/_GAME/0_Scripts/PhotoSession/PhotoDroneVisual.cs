using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Owns the visual resources across the scene transition. No gameplay components are copied.
public sealed class PhotoDroneVisual : MonoBehaviour
{
    public static PhotoDroneVisual Pending { get; private set; }
    public string ReturnScene { get; private set; }
    private readonly List<Object> _owned = new();

    public static PhotoDroneVisual Create(IEnumerable<Renderer> renderers, string returnScene)
    {
        if (Pending != null) PhotoCapture.Release(Pending.gameObject);
        var root = new GameObject("Photo drone");
        root.SetActive(false);
        var visual = root.AddComponent<PhotoDroneVisual>();
        visual.ReturnScene = returnScene;
        var meshes = new Dictionary<Mesh, Mesh>();
        var materials = new Dictionary<Material, Material>();
        var seen = new HashSet<Renderer>();
        var transforms = new Dictionary<Transform, Transform>();
        var block = new MaterialPropertyBlock();
        bool hasBounds = false;
        var bounds = new Bounds();
        try
        {
            foreach (var source in renderers)
            {
                if (source == null || !source.enabled || !source.gameObject.activeInHierarchy || !seen.Add(source)) continue;
                bool outline = false;
                for (var ancestor = source.transform; ancestor != null; ancestor = ancestor.parent)
                    if (ancestor.name == "Outline") { outline = true; break; }
                if (outline) continue;
                Mesh mesh = null;
                if (source is MeshRenderer && source.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
                if (mesh == null) continue;
                if (!hasBounds) bounds = source.bounds;
                else bounds.Encapsulate(source.bounds);
                hasBounds = true;
                var part = CopyTransform(source.transform, root.transform, transforms).gameObject;
                part.AddComponent<MeshFilter>();
                part.AddComponent<MeshRenderer>();
                if (!meshes.TryGetValue(mesh, out var copy))
                {
                    copy = Instantiate(mesh);
                    meshes.Add(mesh, copy);
                    visual._owned.Add(copy);
                }
                part.GetComponent<MeshFilter>().sharedMesh = copy;
                var renderer = part.GetComponent<MeshRenderer>();
                var slots = source.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var original = slots[i];
                    if (original == null) continue;
                    if (!materials.TryGetValue(original, out var material))
                    {
                        material = new Material(original);
                        materials.Add(original, material);
                        visual._owned.Add(material);
                    }
                    slots[i] = material;
                }
                renderer.sharedMaterials = slots;
                source.GetPropertyBlock(block);
                renderer.SetPropertyBlock(block);
                for (int i = 0; i < slots.Length; i++)
                {
                    source.GetPropertyBlock(block, i);
                    renderer.SetPropertyBlock(block, i);
                }
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (!hasBounds) throw new System.InvalidOperationException("У выбранного дрона нет видимых деталей.");
            // Pivot at the visual centre; preserve relative geometry and normalize only oversized previews.
            float scale = Mathf.Min(1f, 0.85f / Mathf.Max(0.001f, bounds.size.magnitude));
            foreach (Transform child in root.transform) child.position -= bounds.center;
            root.transform.localScale = Vector3.one * scale;
            if (Application.isPlaying) DontDestroyOnLoad(root);
            Pending = visual;
            return visual;
        }
        catch { PhotoCapture.Release(root); throw; }
    }

    public static PhotoDroneVisual Take()
    {
        var visual = Pending;
        Pending = null;
        return visual;
    }

    private static Transform CopyTransform(Transform source, Transform root, Dictionary<Transform, Transform> copies)
    {
        if (copies.TryGetValue(source, out var copy)) return copy;
        var parent = source.parent != null ? CopyTransform(source.parent, root, copies) : root;
        copy = new GameObject(source.name).transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        copies.Add(source, copy);
        return copy;
    }

    private void OnDestroy()
    {
        if (Pending == this) Pending = null;
        foreach (var asset in _owned) PhotoCapture.Release(asset);
    }
}
