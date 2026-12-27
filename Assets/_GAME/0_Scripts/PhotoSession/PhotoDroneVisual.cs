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
                    // Imported parts are GPU-only in Play Mode. Keep the immutable asset mesh;
                    // do not depend on duplicating data that is no longer retained on the CPU.
                    // Readable, generated meshes (body deformation/cables) need owned snapshots
                    // because their source component destroys them when its scene is unloaded.
                    copy = mesh.isReadable ? Instantiate(mesh) : mesh;
                    meshes.Add(mesh, copy);
                    if (copy != mesh) visual._owned.Add(copy);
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
                    // An empty slot override masks the renderer-wide colour/appearance block.
                    // Leave the slot unset when the source has no material-specific override.
                    if (!block.isEmpty) renderer.SetPropertyBlock(block, i);
                }
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.renderingLayerMask = 1u;
            }
            if (!hasBounds) throw new System.InvalidOperationException("У выбранного дрона нет видимых деталей.");
            // Small frames also need a readable preview; retain all relative part dimensions.
            float scale = 0.85f / Mathf.Max(0.001f, bounds.size.magnitude);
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
