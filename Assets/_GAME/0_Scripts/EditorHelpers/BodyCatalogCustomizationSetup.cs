#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BodyCatalogCustomizationSetup
{
    public const string Folder = "Assets/_GAME/Prefabs/NewParts/Bodies";
    // Enumerate only direct children: archived prefabs in OLD must never be edited.
    public static string[] Paths() => Directory.GetFiles(Folder, "*.prefab", SearchOption.TopDirectoryOnly)
        .Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Edit Mode outside Prefab Stage only.");
        foreach (var path in Paths())
        {
            if (path == D6BodyCustomizationSetup.BodyPath) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            Mesh mesh; Material[] materials; PartConfig config;
            try
            {
                config = root.GetComponent<PartViewConfigLink>().Config;
                if (config.PartType != PartType.Body) throw new InvalidOperationException("Not a body: " + path);
                var existing = root.GetComponent<CustomizableBody>();
                if (existing != null) { Debug.Log("Already customizable: " + root.name); continue; }
                var filters = root.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).ToArray();
                if (filters.Length != 1) throw new InvalidOperationException("Expected one body shell: " + path);
                var filter = filters[0]; materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                var matrix = root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                mesh = null;
                for (int slices = 24; slices >= 4; slices -= 4)
                {
                    try { mesh = D6BodyCustomizationSetup.BuildMesh(filter.sharedMesh, matrix, slices); break; }
                    catch (InvalidOperationException) when (slices > 4) { }
                }
                mesh.name = root.name + "_CustomizationMesh";
                var meshPath = Folder + "/" + mesh.name + ".asset";
                var previous = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (previous != null) { EditorUtility.CopySerialized(mesh, previous); UnityEngine.Object.DestroyImmediate(mesh); mesh = previous; }
                else AssetDatabase.CreateAsset(mesh, meshPath);
                D6BodyCustomizationSetup.ConfigureBody(root, mesh, materials);
                config.HasConstantMaterial = false;
                config.LocalCenterOfMass = mesh.bounds.center;
                EditorUtility.SetDirty(config);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log(root.name + ": customizable, " + mesh.triangles.Length / 3 + " triangles, bounds " + mesh.bounds.size);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            D6BodyCustomizationSetup.UpdateMenu(config, mesh, materials);
        }
        AssetDatabase.SaveAssets();
    }

    public static void MatchD6Size()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var reference = AssetDatabase.LoadAssetAtPath<GameObject>(D6BodyCustomizationSetup.BodyPath).GetComponent<CustomizableBody>();
        var size = Vector3.Scale(reference.SourceBounds.size, reference.Shell.transform.lossyScale);
        float target = Mathf.Max(size.x, size.y, size.z);
        foreach (var path in Paths())
        {
            if (path == D6BodyCustomizationSetup.BodyPath) continue;
            var root = PrefabUtility.LoadPrefabContents(path);
            Mesh mesh; Material[] materials; PartConfig config;
            try
            {
                var body = root.GetComponent<CustomizableBody>(); mesh = body.SourceMesh;
                float factor = target / Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++) vertices[i] *= factor;
                mesh.vertices = vertices; mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
                foreach (Transform child in root.transform)
                    if (child != body.Shell.transform) { child.localPosition *= factor; child.localScale *= factor; }
                body.CommitGeometry(); D6BodyInteractionFixSetup.ConfigureColliders(root);
                var marker = root.GetComponentInChildren<CenterOfMassMarker>(true);
                if (marker != null) marker.transform.position = root.transform.TransformPoint(mesh.bounds.center);
                config = root.GetComponent<PartViewConfigLink>().Config; config.LocalCenterOfMass = mesh.bounds.center;
                EditorUtility.SetDirty(config); materials = body.Shell.GetComponent<MeshRenderer>().sharedMaterials;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log(root.name + " matched D6 size: " + mesh.bounds.size.ToString("F4"));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            D6BodyCustomizationSetup.UpdateMenu(config, mesh, materials);
        }
        AssetDatabase.SaveAssets();
    }
}
#endif
