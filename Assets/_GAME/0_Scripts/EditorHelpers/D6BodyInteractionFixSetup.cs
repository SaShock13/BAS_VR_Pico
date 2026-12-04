#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class D6BodyInteractionFixSetup
{
    public static void ConfigureColliders(GameObject root)
    {
        var body = root.GetComponent<CustomizableBody>();
        var shell = body.Shell.transform;
        var data = new SerializedObject(body);
        var list = data.FindProperty("bodyColliders"); list.arraySize = 4;
        var grab = root.GetComponent<XRGrabInteractable>(); grab.colliders.Clear();
        for (int i = 0; i < 4; i++)
        {
            var child = shell.Find("BodyCollider_" + i);
            if (child == null) { child = new GameObject("BodyCollider_" + i).transform; child.SetParent(shell, false); }
            child.localPosition = Vector3.zero; child.localRotation = Quaternion.identity; child.localScale = Vector3.one;
            child.gameObject.layer = root.layer;
            var box = child.GetComponent<BoxCollider>(); if (box == null) box = child.gameObject.AddComponent<BoxCollider>();
            list.GetArrayElementAtIndex(i).objectReferenceValue = box; grab.colliders.Add(box);
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        foreach (var sphere in root.GetComponentsInChildren<SphereCollider>(true))
        {
            if (!sphere.isTrigger) continue;
            var scale = sphere.transform.lossyScale;
            sphere.radius = .02f / Mathf.Max(.0001f, Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        }
        body.CommitGeometry();
        EditorUtility.SetDirty(body); EditorUtility.SetDirty(grab);
    }

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new System.InvalidOperationException("Edit Mode only.");
        var prefab = PrefabUtility.LoadPrefabContents(D6BodyCustomizationSetup.BodyPath);
        try { ConfigureColliders(prefab); PrefabUtility.SaveAsPrefabAsset(prefab, D6BodyCustomizationSetup.BodyPath); }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
        foreach (var body in Object.FindObjectsByType<CustomizableBody>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (body.gameObject.scene.IsValid() && !EditorSceneManager.IsPreviewScene(body.gameObject.scene)) ConfigureColliders(body.gameObject);

        const string folder = "Assets/_GAME/Prefabs/NewParts/BottomPlate/";
        var reference = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "R1_FrameBottomPlate.prefab")
            .GetComponentsInChildren<SocketView>(true).First(s => s.AllowedTypes.Contains(PartType.Body));
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(D6BodyCustomizationSetup.MeshPath);
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder.TrimEnd('/') }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponentsInChildren<SocketView>(true).Any(s => s.AllowedTypes.Contains(PartType.Body))) continue;
                var socket = Object.Instantiate(reference.gameObject, root.transform, false);
                socket.name = "BodySocket";
                var bounds = new Bounds(); bool first = true;
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null || filter.transform.IsChildOf(socket.transform)) continue;
                    var b = filter.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var p = root.transform.InverseTransformPoint(filter.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                        if (first) { bounds = new Bounds(p, Vector3.zero); first = false; } else bounds.Encapsulate(p);
                    }
                }
                socket.transform.localPosition = new Vector3(bounds.center.x, bounds.max.y + .001f - mesh.bounds.min.y, bounds.center.z);
                socket.transform.localRotation = Quaternion.identity; socket.transform.localScale = Vector3.one;
                var view = socket.GetComponent<SocketView>();
                var so = new SerializedObject(view); so.FindProperty("_socketId").stringValue = "mount/Body/0"; so.ApplyModifiedPropertiesWithoutUndo();
                if (view.AttachPoint != null) view.AttachPoint.localPosition = Vector3.zero;
                foreach (var sphere in socket.GetComponentsInChildren<SphereCollider>(true)) { sphere.center = mesh.bounds.center; sphere.radius = .035f; }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Debug.Log("Added body socket: " + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log("D6 interaction fixes applied.");
    }
}
#endif
