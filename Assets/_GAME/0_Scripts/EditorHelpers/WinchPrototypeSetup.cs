#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class WinchPrototypeSetup
{
    private const string Folder = "Assets/_GAME/Prefabs/NewParts/Winch";
    private const string ConfigFolder = "Assets/_GAME/0_Scripts/ASSYMBLY_System/DOMAIN/Parts/NewParts/Winch";

    [MenuItem("Tools/BAS VR/Setup Winch Cargo")]
    public static void SetupCargo()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        string path = FlightEnvironmentSetup.EnvironmentPath;
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            if (scene.isDirty) throw new InvalidOperationException("Save the flight environment scene first.");
            var context = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FlightEnvironmentContext>(true)).Single();
            var pickup = context.missionPoints.Single(p => p.Id == MissionPointId.Pickup);
            var support = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BoxCollider>(true))
                .Where(c => !c.isTrigger && c.enabled && c.attachedRigidbody == null &&
                    c.gameObject.activeInHierarchy && c.name.StartsWith("Cube", StringComparison.Ordinal) &&
                    c.bounds.size.x >= .5f && c.bounds.size.z >= .5f && c.bounds.size.y >= .5f)
                .OrderBy(c => (c.bounds.center - pickup.transform.position).sqrMagnitude).First();
            const string materialPath = "Assets/_GAME/Configs/WinchCargoBlack.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetColor("_BaseColor", Color.black);
            material.SetFloat("_Smoothness", .15f);
            EditorUtility.SetDirty(material);
            var cargo = context.cargo;
            // Legacy cargo is a component on the pickup marker; preserve that marker.
            if (cargo != null && cargo.GetComponent<MissionPoint>() != null)
            {
                UnityEngine.Object.DestroyImmediate(cargo);
                cargo = null;
            }
            if (cargo == null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cube, scene);
                cube.transform.SetParent(context.transform, true);
                cube.AddComponent<Rigidbody>();
                cargo = cube.AddComponent<Cargo>();
            }
            cargo.name = "Winch Cargo - Black Cube 20cm";
            cargo.gameObject.SetActive(true);
            cargo.transform.localScale = Vector3.one * .20f;
            cargo.transform.rotation = Quaternion.identity;
            cargo.transform.position = new Vector3(support.bounds.center.x, support.bounds.max.y + .102f, support.bounds.center.z);
            cargo.GetComponent<MeshRenderer>().sharedMaterial = material;
            var body = cargo.GetComponent<Rigidbody>();
            body.mass = .15f;
            body.isKinematic = false;
            body.useGravity = true;
            body.linearDamping = .3f;
            body.angularDamping = 1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            context.cargo = cargo;
            pickup.transform.position = cargo.transform.position;
            EditorUtility.SetDirty(context);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path);
            AssetDatabase.SaveAssets();
            Debug.Log($"Winch cargo: black 0.2m cube at {cargo.transform.position}, on {support.name} at {support.transform.position}.");
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    [MenuItem("Tools/BAS VR/Setup Winch Prototype")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Exit Play Mode and Prefab Mode before setup.");
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new InvalidOperationException("Addressables settings missing.");
        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(ConfigFolder);
        AssetDatabase.Refresh();
        string configPath = ConfigFolder + "/WinchConfig.asset";
        var config = AssetDatabase.LoadAssetAtPath<PartConfig>(configPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<PartConfig>();
            AssetDatabase.CreateAsset(config, configPath);
        }
        config.PartId = "newparts/Winch/Winch";
        config.PrefabAddress = "Parts/Winch/Winch";
        config.PartType = PartType.Winch;
        config.DisplayName = "Лебёдка";
        config.Description = "Захват груза тросом. Выпуск и сброс: две Grab-кнопки одновременно.";
        config.AdditionalInfo = "Длина троса 20 см; повторное нажатие отсоединяет груз и убирает трос.";
        config.Mass = 0.08f;
        config.LocalCenterOfMass = Vector3.zero;
        var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Winch.mat");
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader missing.");
            material = new Material(shader);
            material.SetColor("_BaseColor", new Color(.18f, .22f, .25f));
            AssetDatabase.CreateAsset(material, Folder + "/Winch.mat");
        }
        var root = new GameObject("Winch");
        try
        {
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Winch Housing";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = new Vector3(.10f, .05f, .07f);
            // Bake dimensions so menu previews also show a rectangular housing.
            string meshPath = Folder + "/WinchHousing.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = UnityEngine.Object.Instantiate(visual.GetComponent<MeshFilter>().sharedMesh);
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++) vertices[i] = Vector3.Scale(vertices[i], visual.transform.localScale);
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            visual.GetComponent<MeshFilter>().sharedMesh = mesh;
            visual.GetComponent<BoxCollider>().size = new Vector3(.10f, .05f, .07f);
            visual.transform.localScale = Vector3.one;
            visual.GetComponent<MeshRenderer>().sharedMaterial = material;
            var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/Parts/Controller1.prefab");
            root.layer = template.layer;
            visual.layer = template.layer;
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.mass = config.Mass;
            var grab = root.AddComponent<XRGrabInteractable>();
            EditorUtility.CopySerialized(template.GetComponent<XRGrabInteractable>(), grab);
            grab.attachTransform = null;
            grab.secondaryAttachTransform = null;
            grab.colliders.Clear();
            grab.colliders.Add(visual.GetComponent<Collider>());
            grab.interactionLayers = 1;
            grab.retainTransformParent = false;
            grab.throwOnDetach = false;
            grab.trackScale = false;
            root.AddComponent<PartViewConfigLink>().Config = config;
            root.AddComponent<WinchMount>().CableMaterial = material;
            var center = new GameObject("CenterOfMass");
            center.transform.SetParent(root.transform, false);
            center.AddComponent<CenterOfMassMarker>();
            config.Prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Winch.prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(Folder + "/Winch.prefab"),
            settings.FindGroup("New Parts") ?? settings.DefaultGroup).SetAddress(config.PrefabAddress);
        EditorUtility.SetDirty(settings);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        NewPartsMigration.RegisterInScenes(new List<PartConfig> { config });
        ArmCoverPrototypeSetup.AddMenuEntry(config);
        ConfigureSockets();
        AssetDatabase.SaveAssets();
        DroneAttachmentModelSetup.Run();
        Verify();
        Debug.Log("Winch prototype configured: part, menu, Addressables and bottom-plate sockets.");
    }

    [MenuItem("Tools/BAS VR/Verify Winch Prototype")]
    public static void Verify()
    {
        var config = AssetDatabase.LoadAssetAtPath<PartConfig>(ConfigFolder + "/WinchConfig.asset");
        if (config == null || config.PartType != PartType.Winch || config.Prefab == null || config.Mass <= 0f)
            throw new InvalidOperationException("Winch part configuration is incomplete.");
        var prefab = config.Prefab;
        var mount = prefab.GetComponent<WinchMount>();
        if (mount == null || mount.CableMaterial == null || prefab.GetComponent<Rigidbody>() == null ||
            prefab.GetComponent<XRGrabInteractable>()?.colliders.Count != 2 || mount.HookVisual == null)
            throw new InvalidOperationException("Winch prefab components are incomplete.");
        if (Vector3.Distance(prefab.GetComponentInChildren<MeshFilter>().sharedMesh.bounds.size,
                new Vector3(.07f, .044925f, .03174f)) > .0001f)
            throw new InvalidOperationException("Winch housing dimensions are incorrect.");
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab)))?.address != config.PrefabAddress)
            throw new InvalidOperationException("Winch Addressables registration is missing.");
        var menu = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab");
        var entries = new SerializedObject(menu.GetComponent<MenuPartCreationView>()).FindProperty("entries");
        int menuEntries = 0;
        for (int i = 0; i < entries.arraySize; i++)
        {
            var entry = entries.GetArrayElementAtIndex(i);
            if (entry.FindPropertyRelative("config").objectReferenceValue != config) continue;
            if (entry.FindPropertyRelative("button").objectReferenceValue == null ||
                entry.FindPropertyRelative("previewTransform").objectReferenceValue == null)
                throw new InvalidOperationException("Winch menu button/preview is missing.");
            menuEntries++;
        }
        if (menuEntries != 1) throw new InvalidOperationException("Expected exactly one winch menu entry.");
        int plates = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { NewPartsMigration.Root + "/BottomPlate" }))
        {
            var plate = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            var sockets = plate.GetComponentsInChildren<SocketView>(true)
                .Where(s => s.AllowedTypes != null && s.AllowedTypes.Contains(PartType.Winch)).ToArray();
            if (sockets.Length != 1 || sockets[0].AttachPoint == null || !sockets[0].enabled)
                throw new InvalidOperationException("Expected one active winch socket on " + plate.name);
            plates++;
        }
        if (plates == 0) throw new InvalidOperationException("No bottom plates checked.");
        Debug.Log($"Winch verification passed: rectangular prefab, XR grab, Addressables, one menu entry, {plates} plate sockets.");
    }

    private static void ConfigureSockets()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { NewPartsMigration.Root + "/BottomPlate" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponentsInChildren<SocketView>(true).Any(s => s.AllowedTypes.Contains(PartType.Winch))) continue;
                var template = root.GetComponentsInChildren<SocketView>(true).FirstOrDefault();
                if (template == null) throw new InvalidOperationException("No socket template on " + path);
                var socket = UnityEngine.Object.Instantiate(template.gameObject, root.transform, false);
                socket.name = "WinchSocket";
                socket.SetActive(true);
                // Place underneath the plate; winch geometry stays clear of the root collider.
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool found = false;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var point = root.transform.InverseTransformPoint(renderer.bounds.min);
                    if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; }
                    else bounds.Encapsulate(point);
                }
                socket.transform.localPosition = new Vector3(0f, bounds.min.y - .027f, 0f);
                socket.transform.localRotation = Quaternion.identity;
                socket.transform.localScale = Vector3.one;
                var view = socket.GetComponent<SocketView>();
                var data = new SerializedObject(view);
                data.FindProperty("_socketId").stringValue = "mount/Winch/0";
                var allowed = data.FindProperty("AllowedTypes");
                allowed.arraySize = 1;
                allowed.GetArrayElementAtIndex(0).intValue = (int)PartType.Winch;
                data.ApplyModifiedPropertiesWithoutUndo();
                if (view.AttachPoint != null)
                {
                    view.AttachPoint.localPosition = Vector3.zero;
                    view.AttachPoint.localRotation = Quaternion.identity;
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
#endif
