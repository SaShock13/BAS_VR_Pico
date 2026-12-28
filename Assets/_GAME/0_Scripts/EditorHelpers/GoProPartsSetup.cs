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

/// <summary>Repeatable import/setup. Meshes stay linked to editable FBX assets.</summary>
public static class GoProPartsSetup
{
    public const string ModelFolder = "Assets/_GAME/3D_Models/GoPro";
    public const string PrefabFolder = "Assets/_GAME/Prefabs/NewParts/GoPro";
    public const string ConfigFolder = "Assets/_GAME/0_Scripts/ASSYMBLY_System/DOMAIN/Parts/NewParts/GoPro";
    public const string BodySocketId = "mount/CameraMount/0";
    public const string CameraSocketId = "mount/Camera/0";
    private const string TemplatePath = "Assets/_GAME/Prefabs/NewParts/Tech/FPV_Camera.prefab";
    private const string MaterialPath = ModelFolder + "/GoPro_Plastic.mat";

    [MenuItem("Tools/BAS VR/Setup GoPro Camera and Mount")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Exit Play Mode and Prefab Mode before GoPro setup.");
        Directory.CreateDirectory(PrefabFolder);
        Directory.CreateDirectory(ConfigFolder);
        AssetDatabase.Refresh();
        var material = ImportMaterial();
        var camera = BuildPart("GoPro_Camera", PartType.Camera, "Экшн-камера GoPro", .153f, material);
        var mount = BuildPart("GoPro_Mount", PartType.CameraMount, "Крепление GoPro", .025f, material);
        ConfigureBodySockets();
        AssetDatabase.SaveAssets();
        NewPartsMigration.RegisterInScenes(new List<PartConfig> { camera, mount });
        ArmCoverPrototypeSetup.AddMenuEntry(camera, "OtherParts");
        ArmCoverPrototypeSetup.AddMenuEntry(mount, "OtherParts");
        RefreshMenuPreviews(camera, mount);
        AssetDatabase.SaveAssets();
        Validate();
        Debug.Log("GoPro ready: separate FBX-backed prefabs, 7000 triangles, electronics menu, body → mount → camera sockets.");
    }

    private static Material ImportMaterial()
    {
        foreach (var suffix in new[] { "BaseColor", "Normal", "MetallicSmoothness" })
        {
            string path = ModelFolder + "/Textures/GoPro_" + suffix + ".png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new InvalidOperationException("Missing texture: " + path);
            importer.textureType = suffix == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = suffix == "BaseColor";
            importer.alphaSource = suffix == "MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 2;
            importer.isReadable = false;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android", overridden = true, maxTextureSize = 2048,
                format = TextureImporterFormat.ASTC_6x6, compressionQuality = 80
            });
            importer.SaveAndReimport();
        }
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit missing.");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.SetColor("_BaseColor", Color.white);
        material.SetTexture("_BaseMap", Texture("BaseColor"));
        material.SetTexture("_BumpMap", Texture("Normal"));
        material.SetFloat("_BumpScale", 1f);
        material.EnableKeyword("_NORMALMAP");
        material.SetTexture("_MetallicGlossMap", Texture("MetallicSmoothness"));
        material.SetFloat("_Smoothness", 1f);
        material.SetFloat("_SmoothnessTextureChannel", 0f);
        material.SetFloat("_WorkflowMode", 1f);
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        material.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
        material.SetFloat("_Surface", 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Texture2D Texture(string suffix) =>
        AssetDatabase.LoadAssetAtPath<Texture2D>(ModelFolder + "/Textures/GoPro_" + suffix + ".png");

    private static PartConfig BuildPart(string name, PartType type, string displayName, float mass, Material material)
    {
        string modelPath = ModelFolder + "/" + name + ".fbx";
        var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (importer == null) throw new InvalidOperationException("Missing FBX: " + modelPath);
        importer.globalScale = 1f;
        importer.useFileScale = true;
        // The static FBX exporter already bakes the axis transform. Baking it again reverses the lens.
        importer.bakeAxisConversion = false;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.addCollider = false;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "MAT_GoPro_Plastic_Atlas"), material);
        importer.SaveAndReimport();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        var template = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath);
        if (model == null || template == null) throw new InvalidOperationException("Missing FBX or camera template.");
        string configPath = ConfigFolder + "/" + name + "Config.asset";
        var config = AssetDatabase.LoadAssetAtPath<PartConfig>(configPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<PartConfig>();
            AssetDatabase.CreateAsset(config, configPath);
        }
        config.PartId = "newparts/GoPro/" + name;
        config.PrefabAddress = "Parts/GoPro/" + name;
        config.PartType = type;
        config.DisplayName = displayName;
        config.HasConstantMaterial = true;
        config.Mass = mass;
        config.Description = type == PartType.CameraMount
            ? "Крепление экшн-камеры. Устанавливается на верхнюю переднюю поверхность корпуса; камера крепится сверху."
            : "Экшн-камера с передним экраном. Устанавливается на крепление GoPro.";
        config.AdditionalInfo = "Размеры и масса ориентировочные. Модель по референсу; редактируемый исходник — отдельный FBX.";

        // Clone the project's existing camera interaction setup, replacing only its visual/collider data.
        var root = UnityEngine.Object.Instantiate(template);
        root.name = name;
        try
        {
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            foreach (var collider in root.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(collider);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.scene);
            visual.name = "Model";
            visual.transform.SetParent(root.transform, false);
            foreach (var t in visual.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.layer;
            foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>(true)) renderer.sharedMaterial = material;
            var bounds = LocalVisualBounds(root);
            config.LocalCenterOfMass = bounds.center;
            config.InfoCharacteristics = new[]
            {
                new PartConfig.InfoCharacteristic { Label = "Габариты Ш × В × Г", Value =
                    $"{bounds.size.x * 1000f:F0} × {bounds.size.y * 1000f:F0} × {bounds.size.z * 1000f:F0}", Unit = "мм" },
                new PartConfig.InfoCharacteristic { Label = "Треугольники", Value = type == PartType.CameraMount ? "2500" : "4500", Unit = "" }
            };
            var colliders = new List<Collider>();
            if (type == PartType.CameraMount)
            {
                colliders.Add(Box(root, new Vector3(0, .003f, 0), new Vector3(.033f, .006f, .033f)));
                colliders.Add(Box(root, new Vector3(0, .027f, 0), new Vector3(.026f, .044f, .026f)));
                colliders.Add(Box(root, new Vector3(-.036f, .035f, 0), new Vector3(.039f, .024f, .024f)));
                AddSocket(root, "GoProCameraSocket", CameraSocketId, PartType.Camera,
                    new Vector3(0, .0495f, 0), Quaternion.identity, .022f);
                colliders.Add(ConfigureArticulatedMount(root, visual));
            }
            else colliders.Add(Box(root, bounds.center, bounds.size));
            var grab = root.GetComponent<XRGrabInteractable>();
            grab.attachTransform = null;
            grab.secondaryAttachTransform = null;
            grab.colliders.Clear();
            grab.colliders.AddRange(colliders);
            grab.retainTransformParent = false;
            grab.throwOnDetach = false;
            grab.trackScale = false;
            var rb = root.GetComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false; rb.mass = mass;
            root.GetComponent<PartViewConfigLink>().Config = config;
            var center = new GameObject("CenterOfMass", typeof(CenterOfMassMarker));
            center.transform.SetParent(root.transform, false);
            center.transform.localPosition = bounds.center;
            config.Prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + name + ".prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) throw new InvalidOperationException("Addressables settings missing.");
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(PrefabFolder + "/" + name + ".prefab"),
            settings.FindGroup("New Parts") ?? settings.DefaultGroup).SetAddress(config.PrefabAddress);
        EditorUtility.SetDirty(settings);
        EditorUtility.SetDirty(config);
        return config;
    }

    private static BoxCollider Box(GameObject root, Vector3 center, Vector3 size)
    {
        var box = root.AddComponent<BoxCollider>();
        box.center = center; box.size = size;
        return box;
    }

    private static Collider ConfigureArticulatedMount(GameObject root, GameObject visual)
    {
        // Unpack transforms only; both meshes still reference the FBX sub-assets.
        if (PrefabUtility.IsAnyPrefabInstanceRoot(visual))
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var upper = visual.GetComponentsInChildren<MeshFilter>(true)
            .Single(f => f.name == "GoPro_Mount_Upper").transform;
        var pivot = new GameObject("UpperPivot").transform;
        pivot.SetParent(root.transform, false);
        pivot.localPosition = new Vector3(0, .035f, 0);
        upper.SetParent(pivot, true);
        root.transform.Find("GoProCameraSocket").SetParent(pivot, true);
        var geometry = root.AddComponent<CameraMountGeometry>();
        var data = new SerializedObject(geometry);
        data.FindProperty("upperPivot").objectReferenceValue = pivot;
        data.ApplyModifiedPropertiesWithoutUndo();
        // The fixed fork stops at the hinge; the plate collider follows the moving platform.
        var fixedBoxes = root.GetComponents<BoxCollider>();
        fixedBoxes[1].center = new Vector3(0, .0245f, 0);
        fixedBoxes[1].size = new Vector3(.026f, .039f, .026f);
        pivot.gameObject.layer = root.layer;
        return Box(pivot.gameObject, new Vector3(0, .007f, 0), new Vector3(.044f, .014f, .026f));
    }

    private static void RefreshMenuPreviews(params PartConfig[] configs)
    {
        const string menuPath = "Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab";
        var root = PrefabUtility.LoadPrefabContents(menuPath);
        try
        {
            var menuData = new SerializedObject(root.GetComponent<MenuPartCreationView>());
            var entries = menuData.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                var config = entry.FindPropertyRelative("config").objectReferenceValue as PartConfig;
                if (!configs.Contains(config)) continue;
                var previous = entry.FindPropertyRelative("previewTransform").objectReferenceValue as Transform;
                var parent = previous.parent;
                UnityEngine.Object.DestroyImmediate(previous.gameObject);
                var preview = new GameObject("GoProPreview").transform;
                preview.SetParent(parent, false);
                foreach (var filter in config.Prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (filter.sharedMesh == null || renderer == null || !renderer.enabled) continue;
                    var child = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer));
                    child.transform.SetParent(preview, false);
                    var matrix = config.Prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    child.transform.localPosition = matrix.GetColumn(3);
                    child.transform.localRotation = matrix.rotation;
                    child.transform.localScale = matrix.lossyScale;
                    child.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    var copy = child.GetComponent<MeshRenderer>(); copy.sharedMaterials = renderer.sharedMaterials;
                    copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; copy.receiveShadows = false;
                }
                var bounds = LocalVisualBounds(config.Prefab);
                float factor = 170f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                preview.localScale = Vector3.one * factor;
                preview.localPosition = -bounds.center * factor;
                entry.FindPropertyRelative("previewTransform").objectReferenceValue = preview;
            }
            menuData.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, menuPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void AddSocket(GameObject root, string name, string id, PartType accepted,
        Vector3 position, Quaternion rotation, float radius)
    {
        var existing = root.transform.Find(name);
        var socket = existing != null ? existing.gameObject : new GameObject(name);
        socket.transform.SetParent(root.transform, false);
        socket.transform.localPosition = position;
        socket.transform.localRotation = rotation;
        socket.transform.localScale = Vector3.one;
        socket.layer = root.layer;
        var attach = socket.transform.Find("AttachPoint");
        if (attach == null)
        {
            attach = new GameObject("AttachPoint").transform;
            attach.SetParent(socket.transform, false);
        }
        var region = socket.GetComponent<SphereCollider>();
        if (region == null) region = socket.AddComponent<SphereCollider>();
        region.center = Vector3.zero; region.radius = radius; region.isTrigger = true;
        var xr = socket.GetComponent<HoverOnlySocketInteractor>();
        if (xr == null) xr = socket.AddComponent<HoverOnlySocketInteractor>();
        xr.interactionLayers = 1;
        xr.attachTransform = attach;
        xr.showInteractableHoverMeshes = false;
        xr.hoverSocketSnapping = false;
        var xrData = new SerializedObject(xr);
        xrData.FindProperty("_mountProximityCollider").objectReferenceValue = region;
        xrData.ApplyModifiedPropertiesWithoutUndo();
        var view = socket.GetComponent<SocketView>();
        if (view == null) view = socket.AddComponent<SocketView>();
        var data = new SerializedObject(view);
        data.FindProperty("_socketId").stringValue = id;
        var allowed = data.FindProperty("AllowedTypes"); allowed.arraySize = 1;
        allowed.GetArrayElementAtIndex(0).intValue = (int)accepted;
        data.FindProperty("AttachPoint").objectReferenceValue = attach;
        data.FindProperty("_previewAnchor").objectReferenceValue = attach;
        data.FindProperty("_socketInteractor").objectReferenceValue = xr;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static IEnumerable<string> BodyPaths() => AssetDatabase.FindAssets("t:PartConfig",
            new[] { NewPartsMigration.ConfigRoot })
        .Select(g => AssetDatabase.LoadAssetAtPath<PartConfig>(AssetDatabase.GUIDToAssetPath(g)))
        .Where(c => c != null && c.PartType == PartType.Body && c.Prefab != null)
        .Select(c => AssetDatabase.GetAssetPath(c.Prefab)).Distinct();

    private static void ConfigureBodySockets()
    {
        foreach (string path in BodyPaths())
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var existing = root.GetComponentsInChildren<SocketView>(true).FirstOrDefault(s => s.SocketId == BodySocketId);
                if (existing != null) continue; // Preserve manually refined socket positions on subsequent imports.
                var shell = root.GetComponent<CustomizableBody>()?.Shell;
                var filters = shell != null ? new[] { shell } : root.GetComponentsInChildren<MeshFilter>(true)
                    .Where(f => f.sharedMesh != null && f.GetComponentInParent<SocketView>() == null &&
                        f.GetComponent<MeshRenderer>() != null && f.GetComponent<MeshRenderer>().enabled &&
                        IsActiveBelow(f.transform, root.transform) &&
                        !f.name.Contains("Outline") && !f.name.Contains("Ring") && !f.name.Contains("Handle")).ToArray();
                if (!FindFrontRoof(root.transform, filters, out var point, out var normal))
                    throw new InvalidOperationException("No upper-front surface found for " + path);
                var forward = Vector3.ProjectOnPlane(Vector3.forward, normal).normalized;
                AddSocket(root, "GoProMountSocket", BodySocketId, PartType.CameraMount,
                    point + normal * .0002f, Quaternion.LookRotation(forward, normal), .025f);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static bool IsActiveBelow(Transform child, Transform root)
    {
        for (var t = child; t != null && t != root; t = t.parent)
            if (!t.gameObject.activeSelf) return false;
        return true;
    }

    // Editor-only ray/triangle sampling of the visible shell, not its oversized box collider.
    private static bool FindFrontRoof(Transform root, MeshFilter[] filters, out Vector3 point, out Vector3 normal)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var bounds = new Bounds(); bool first = true;
        foreach (var filter in filters)
        {
            var mesh = filter.sharedMesh;
            var matrix = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            int offset = vertices.Count;
            foreach (var v in mesh.vertices)
            {
                var p = matrix.MultiplyPoint3x4(v); vertices.Add(p);
                if (first) { bounds = new Bounds(p, Vector3.zero); first = false; } else bounds.Encapsulate(p);
            }
            triangles.AddRange(mesh.triangles.Select(t => t + offset));
        }
        point = Vector3.zero; normal = Vector3.up;
        if (first) return false;
        foreach (float t in new[] { .82f, .76f, .70f, .64f })
        foreach (float side in new[] { 0f, -.15f, .15f, -.3f, .3f })
        {
            float x = bounds.center.x + side * bounds.size.x;
            float z = Mathf.Lerp(bounds.min.z, bounds.max.z, t);
            if (!RoofAt(vertices, triangles, x, z, out var hit, out var n)) continue;
            bool supported = true;
            foreach (var delta in new[] { new Vector2(.012f, 0), new Vector2(-.012f, 0), new Vector2(0, .012f), new Vector2(0, -.012f) })
            {
                if (!RoofAt(vertices, triangles, x + delta.x, z + delta.y, out var support, out _)) { supported = false; break; }
                float predictedY = hit.y - (n.x * delta.x + n.z * delta.y) / n.y;
                if (Mathf.Abs(support.y - predictedY) > .005f) { supported = false; break; }
            }
            if (!supported) continue;
            point = hit; normal = n; return true;
        }
        // Thin framed legacy bodies may not have a full 24mm-wide pad. Still use a real roof hit.
        foreach (float t in new[] { .82f, .76f, .70f, .64f })
        foreach (float side in new[] { 0f, -.15f, .15f, -.3f, .3f })
            if (RoofAt(vertices, triangles, bounds.center.x + side * bounds.size.x,
                Mathf.Lerp(bounds.min.z, bounds.max.z, t), out point, out normal)) return true;
        return false;
    }

    private static bool RoofAt(List<Vector3> vertices, List<int> triangles, float x, float z,
        out Vector3 point, out Vector3 normal)
    {
        float top = float.NegativeInfinity; normal = Vector3.up;
        for (int i = 0; i < triangles.Count; i += 3)
        {
            var a = vertices[triangles[i]]; var b = vertices[triangles[i + 1]]; var c = vertices[triangles[i + 2]];
            float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(den) < 1e-12f) continue;
            float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
            float v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
            if (u < -.00001f || v < -.00001f || u + v > 1.00001f) continue;
            var n = Vector3.Cross(b - a, c - a).normalized;
            if (n.y < 0) n = -n;
            if (n.y < .45f) continue;
            float y = u * a.y + v * b.y + (1f - u - v) * c.y;
            if (y <= top) continue;
            top = y; normal = n;
        }
        point = new Vector3(x, top, z);
        return !float.IsNegativeInfinity(top);
    }

    public static Bounds LocalVisualBounds(GameObject root)
    {
        var bounds = new Bounds(); bool first = true;
        foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.sharedMesh == null) continue;
            var b = f.sharedMesh.bounds;
            var matrix = root.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var p = matrix.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                if (first) { bounds = new Bounds(p, Vector3.zero); first = false; } else bounds.Encapsulate(p);
            }
        }
        return bounds;
    }

    [MenuItem("Tools/BAS VR/Validate GoPro Parts")]
    public static void Validate()
    {
        int total = 0;
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var menu = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab");
        var entries = new SerializedObject(menu.GetComponent<MenuPartCreationView>()).FindProperty("entries");
        foreach (string name in new[] { "GoPro_Camera", "GoPro_Mount" })
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "/" + name + ".prefab");
            if (root == null || root.transform.localScale != Vector3.one) throw new InvalidOperationException("Invalid prefab: " + name);
            var config = root.GetComponent<PartViewConfigLink>()?.Config;
            if (config == null || config.Prefab != root) throw new InvalidOperationException("Config missing: " + name);
            if (settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(root)))?.address != config.PrefabAddress)
                throw new InvalidOperationException("Addressables registration missing: " + name);
            int entryCount = 0;
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("config").objectReferenceValue != config) continue;
                var button = entry.FindPropertyRelative("button").objectReferenceValue as UnityEngine.UI.Button;
                if (button == null || button.GetComponentInParent<ObjectRowManager>(true)?.name != "OtherParts" ||
                    entry.FindPropertyRelative("previewTransform").objectReferenceValue == null)
                    throw new InvalidOperationException("Electronics menu entry/preview missing: " + name);
                entryCount++;
            }
            if (entryCount != 1) throw new InvalidOperationException("Expected exactly one menu entry: " + name);
            var grab = root.GetComponent<XRGrabInteractable>();
            if (grab == null || grab.colliders.Count == 0 || grab.colliders.Any(c => c == null || c.isTrigger))
                throw new InvalidOperationException("Invalid grab colliders: " + name);
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!AssetDatabase.GetAssetPath(f.sharedMesh).EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Mesh must stay linked to FBX: " + name);
                if (f.transform.localScale != Vector3.one || f.transform.localRotation != Quaternion.identity)
                    throw new InvalidOperationException("Unexpected model transform: " + name);
                total += f.sharedMesh.triangles.Length / 3;
            }
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterials.Length != 1 || r.sharedMaterial != material)
                    throw new InvalidOperationException("Shared atlas material missing: " + name);
            if (name == "GoPro_Camera" && Mathf.Abs(LocalVisualBounds(root).size.x - .073972f) > .0001f)
                throw new InvalidOperationException("GoPro must be approximately 74 mm wide at scale 1.");
            if (name == "GoPro_Camera" && LocalVisualBounds(root).center.z <= 0f)
                throw new InvalidOperationException("Camera lens must face the body's +Z nose.");
            if (name == "GoPro_Mount")
            {
                var socket = root.GetComponentsInChildren<SocketView>(true).SingleOrDefault(s => s.SocketId == CameraSocketId);
                if (config.PartType != PartType.CameraMount || socket == null || socket.AttachPoint == null ||
                    socket.AllowedTypes.Length != 1 || socket.AllowedTypes[0] != PartType.Camera)
                    throw new InvalidOperationException("Mount-to-camera socket missing.");
            }
        }
        if (total != 7000) throw new InvalidOperationException("Expected 7000 triangles, got " + total);
        int bodies = 0;
        foreach (string path in BodyPaths())
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var socket = root.GetComponentsInChildren<SocketView>(true).SingleOrDefault(s => s.SocketId == BodySocketId);
            if (socket == null || socket.AttachPoint == null || socket.AllowedTypes.Length != 1 || socket.AllowedTypes[0] != PartType.CameraMount)
                throw new InvalidOperationException("Body mount socket missing: " + path);
            bodies++;
        }
        Debug.Log($"GoPro validation passed: 7000 triangles, unit scale, FBX meshes, shared material, {bodies} body sockets.");
    }
}
#endif
