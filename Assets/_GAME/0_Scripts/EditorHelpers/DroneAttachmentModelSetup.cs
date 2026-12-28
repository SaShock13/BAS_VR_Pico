#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Replaces only the two attachment visuals; prefab GUIDs, catalog entries and sockets survive.
public static class DroneAttachmentModelSetup
{
    public const string WinchPath = "Assets/_GAME/Prefabs/NewParts/Winch/Winch.prefab";
    public const string RigidPath = "Assets/_GAME/Prefabs/NewParts/RigidCargoGrabber/RigidCargoGrabber.prefab";
    public const string ArtPath = "Assets/_GAME/Art/DroneWinch";
    private const string WinchConfig = "Assets/_GAME/0_Scripts/ASSYMBLY_System/DOMAIN/Parts/NewParts/Winch/WinchConfig.asset";
    private const string MenuPath = "Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab";

    [MenuItem("Tools/BAS VR/Install Drone Attachment FBX Models")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Edit Mode outside a prefab stage is required.");
        foreach (var name in new[] { "Winch_Body", "Winch_Grab", "RigidGrab" })
            AssetDatabase.ImportAsset(ArtPath + "/Models/" + name + ".fbx", ImportAssetOptions.ForceUpdate);
        InstallWinch();
        InstallRigid();
        UpdateConfig(WinchConfig, "Трос 20 см; сцепка на нижнем кольце допускает поворот ±20°. Повторное нажатие отпускает груз и убирает захват.");
        UpdateConfig(RigidCargoGrabberSetup.ConfigPath, "Три лапы сходятся вокруг точки захвата и удерживают груз жёстко. Повторное нажатие раскрывает лапы и отпускает груз.");
        UpdateMenuPreviews();
        Verify();
    }

    private static void ClearVisuals(GameObject root)
    {
        var children = root.transform.Cast<Transform>().Where(t => t.name != "CenterOfMass").ToArray();
        foreach (var child in children) UnityEngine.Object.DestroyImmediate(child.gameObject);
    }

    private static GameObject AddModel(string name, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPath + "/Models/" + name + ".fbx");
        if (asset == null) throw new InvalidOperationException("FBX model missing: " + name);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent.gameObject.scene);
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;
        instance.transform.localScale = Vector3.one;
        foreach (var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = parent.gameObject.layer;
        return instance;
    }

    public static Bounds GeometryBounds(Transform space, Transform visual)
    {
        bool any = false;
        var bounds = new Bounds();
        foreach (var filter in visual.GetComponentsInChildren<MeshFilter>(true))
        {
            var local = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var point = space.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                else bounds.Encapsulate(point);
            }
        }
        if (!any) throw new InvalidOperationException("Missing attachment geometry.");
        return bounds;
    }

    private static Transform Point(string name, Transform parent, Vector3 local)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = local;
        return t;
    }

    private static BoxCollider Box(GameObject owner, Bounds bounds)
    {
        var box = owner.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = bounds.size;
        return box;
    }

    private static void SetGrabColliders(GameObject root, params Collider[] shapes)
    {
        var grab = root.GetComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.AddRange(shapes);
    }

    private static void InstallWinch()
    {
        var root = PrefabUtility.LoadPrefabContents(WinchPath);
        try
        {
            ClearVisuals(root);
            var mount = root.GetComponent<WinchMount>();
            mount.RigidCapture = false;
            mount.RigidCargoAnchor = null;
            mount.RigidJaws = new Transform[0];
            var body = AddModel("Winch_Body", root.transform);
            var bodyBounds = GeometryBounds(root.transform, body.transform);
            var bodyShape = Box(body, GeometryBounds(body.transform, body.transform));
            mount.CableExit = new Vector3(0f, bodyBounds.min.y, 0f);
            var hook = AddModel("Winch_Grab", root.transform);
            var hookBounds = GeometryBounds(hook.transform, hook.transform);
            hook.transform.localPosition = mount.CableExit - Vector3.up * hookBounds.max.y;
            mount.HookVisual = hook.transform;
            mount.HookCableAnchor = Point("CableAttachPoint", hook.transform, Vector3.up * hookBounds.max.y);
            mount.HookCargoAnchor = Point("CargoAttachPoint", hook.transform, new Vector3(0f, -.048f, 0f));
            mount.HookCollider = Box(hook, hookBounds);
            mount.CaptureRadius = .008f;
            mount.CableMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_GAME/Configs/WinchCargoBlack.mat");
            SetGrabColliders(root, bodyShape, mount.HookCollider);
            PrefabUtility.SaveAsPrefabAsset(root, WinchPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void InstallRigid()
    {
        var root = PrefabUtility.LoadPrefabContents(RigidPath);
        try
        {
            ClearVisuals(root);
            var mount = root.GetComponent<WinchMount>();
            mount.RigidCapture = true;
            mount.HookVisual = mount.HookCableAnchor = mount.HookCargoAnchor = null;
            mount.HookCollider = null;
            var model = AddModel("RigidGrab", root.transform);
            var all = model.GetComponentsInChildren<Transform>(true);
            mount.RigidJaws = new[] { "A", "B", "C" }.Select(letter => all.Single(t => t.name == "RigidGrab_Jaw_" + letter)).ToArray();
            mount.JawOpenAngle = 22f;
            mount.JawClosedAngle = 0f;
            mount.JawTravelSeconds = .18f;
            foreach (var jaw in mount.RigidJaws) jaw.localRotation = Quaternion.Euler(0f, 22f, 0f);
            mount.RigidCargoAnchor = Point("CargoAttachPoint", root.transform, new Vector3(0f, -.0565f, 0f));
            mount.CaptureRadius = .008f;
            var baseTransform = all.Single(t => t.name == "RigidGrab_Base");
            // The broadphase box covers the solid mount, not the empty space between jaws.
            var shape = Box(model, GeometryBounds(model.transform, baseTransform));
            SetGrabColliders(root, shape);
            PrefabUtility.SaveAsPrefabAsset(root, RigidPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void UpdateConfig(string path, string info)
    {
        var config = AssetDatabase.LoadAssetAtPath<PartConfig>(path);
        config.HasConstantMaterial = true;
        config.AdditionalInfo = info;
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssetIfDirty(config);
    }

    private static Transform CopyVisual(Transform source, Transform parent)
    {
        var copy = new GameObject(source.name).transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        var filter = source.GetComponent<MeshFilter>();
        if (filter != null)
        {
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var renderer = copy.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        foreach (Transform child in source) CopyVisual(child, copy);
        return copy;
    }

    private static void UpdateMenuPreviews()
    {
        var root = PrefabUtility.LoadPrefabContents(MenuPath);
        try
        {
            var so = new SerializedObject(root.GetComponent<MenuPartCreationView>());
            var entries = so.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                var config = entry.FindPropertyRelative("config").objectReferenceValue as PartConfig;
                if (config == null || (config.PartType != PartType.Winch && config.PartType != PartType.RigidCargoGrabber)) continue;
                var previous = (Transform)entry.FindPropertyRelative("previewTransform").objectReferenceValue;
                var parent = previous.parent;
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
                var visual = CopyVisual(config.Prefab.transform, parent);
                visual.localPosition = Vector3.zero;
                visual.localRotation = Quaternion.identity;
                visual.localScale = Vector3.one;
                var bounds = GeometryBounds(visual, visual);
                float factor = 170f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                visual.localScale = Vector3.one * factor;
                visual.localPosition = -bounds.center * factor;
                entry.FindPropertyRelative("previewTransform").objectReferenceValue = visual;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, MenuPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    [MenuItem("Tools/BAS VR/Verify Drone Attachment Models")]
    public static void Verify()
    {
        var winch = AssetDatabase.LoadAssetAtPath<GameObject>(WinchPath).GetComponent<WinchMount>();
        var rigid = AssetDatabase.LoadAssetAtPath<GameObject>(RigidPath).GetComponent<WinchMount>();
        if (winch.HookVisual == null || winch.HookCableAnchor == null || winch.HookCargoAnchor == null ||
            Vector3.Distance(winch.transform.TransformPoint(winch.CableExit), winch.HookCableAnchor.position) > .00001f)
            throw new InvalidOperationException("Winch stowed upper eye is not flush with the housing outlet.");
        if (!rigid.RigidCapture || rigid.RigidCargoAnchor == null || rigid.RigidJaws.Length != 3 || rigid.RigidJaws.Any(t => t == null))
            throw new InvalidOperationException("Rigid model jaw/anchor references are incomplete.");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(ArtPath + "/MAT_FPV_Winch_Atlas.mat");
        foreach (var path in new[] { WinchPath, RigidPath })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab.GetComponentsInChildren<MeshRenderer>().Any(r => r.sharedMaterial != mat) ||
                prefab.GetComponentsInChildren<MeshFilter>().Any(m => !AssetDatabase.GetAssetPath(m.sharedMesh).EndsWith(".fbx")))
                throw new InvalidOperationException("An attachment still uses a prototype mesh or material.");
        }
        Debug.Log("Attachment FBX prefabs verified: flush winch, lower-ring anchor, three articulated jaws and shared PBR material.");
    }
}
#endif
