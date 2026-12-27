#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class CurvedTutorialPanelSetup
{
    [MenuItem("Tools/BAS VR/UI/Match tutorial to drone screen")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        const string core = "Assets/Scenes/ConstructorScene/AssemblyCoreScene.unity";
        var scene = SceneManager.GetSceneByPath(core);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(core, OpenSceneMode.Additive);
        try
        {
            var drone = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DronePanelUI>(true))
                .Single(p => p.name == "Curved Drone Screen Alyx");
            var surface = drone.transform.Find("Surface").GetComponent<MeshFilter>();
            var mesh = surface.sharedMesh;
            var bounds = mesh.bounds;
            var scale = surface.transform.lossyScale;
            var canvasScale = new Vector3(bounds.size.x * Mathf.Abs(scale.x) / 1200f,
                bounds.size.y * Mathf.Abs(scale.y) / 600f, bounds.size.x * Mathf.Abs(scale.z) / 1200f);
            ConfigurePrefab(mesh, canvasScale);
            var view = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TutorialMissionPanel>(true)).Single();
            var binding = new SerializedObject(view);
            binding.FindProperty("assemblyDroneSurface").objectReferenceValue = surface;
            binding.ApplyModifiedPropertiesWithoutUndo();
            var panel = (RectTransform)binding.FindProperty("panel").objectReferenceValue;
            panel.localScale = canvasScale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
            PrefabUtility.RecordPrefabInstancePropertyModifications(view);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        TutorialPanelFrameSetup.Run();
    }

    private static void ConfigurePrefab(Mesh source, Vector3 scale)
    {
        const string path = "Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var view = root.GetComponent<TutorialMissionPanel>();
            var binding = new SerializedObject(view);
            var panel = (RectTransform)binding.FindProperty("panel").objectReferenceValue;
            panel.pivot = new Vector2(.5f, .5f);
            panel.sizeDelta = new Vector2(1200, 600);
            panel.localScale = scale;
            panel.GetComponent<Rigidbody>().excludeLayers = ~0;
            var bounds = source.bounds;
            var points = source.vertices.GroupBy(v => v.x).Select(g => g.First()).OrderBy(v => v.x)
                .Select(v => new Vector2((v.x - bounds.center.x) / bounds.size.x, v.z / bounds.size.x)).ToArray();
            var curve = panel.GetComponent<TutorialPanelCurve>() ?? panel.gameObject.AddComponent<TutorialPanelCurve>();
            curve.Configure(points);

            // Same curvature, with collision coverage extended only to the grab/reset strip.
            const string collisionPath = "Assets/_GAME/Prefabs/UI/CurvedScreen/TutorialInteractionSurface.asset";
            var collision = AssetDatabase.LoadAssetAtPath<Mesh>(collisionPath);
            if (collision == null) { collision = new Mesh { name = "Tutorial interaction surface" }; AssetDatabase.CreateAsset(collision, collisionPath); }
            collision.Clear();
            collision.vertices = source.vertices.Select(v =>
            {
                if (Mathf.Abs(v.y - bounds.min.y) < .001f) v.y -= 90f * bounds.size.y / 600f;
                return v;
            }).ToArray();
            collision.triangles = source.triangles;
            collision.uv = source.uv;
            collision.RecalculateBounds();
            EditorUtility.SetDirty(collision);
            var surface = panel.Find("Interaction surface");
            if (surface == null) { surface = new GameObject("Interaction surface").transform; surface.SetParent(panel, false); }
            surface.gameObject.layer = 0;
            surface.localPosition = new Vector3(-bounds.center.x * 1200 / bounds.size.x, -bounds.center.y * 600 / bounds.size.y, 0);
            surface.localScale = new Vector3(1200 / bounds.size.x, 600 / bounds.size.y, 1200 / bounds.size.x);
            if (!surface.TryGetComponent<MeshCollider>(out var collider)) collider = surface.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = collision;
            var old = panel.GetComponent<BaseRaycaster>();
            if (old != null && old is not CurvedScreenRaycaster) UnityEngine.Object.DestroyImmediate(old);
            var raycaster = panel.GetComponent<CurvedScreenRaycaster>() ?? panel.gameObject.AddComponent<CurvedScreenRaycaster>();
            var ray = new SerializedObject(raycaster);
            ray.FindProperty("screen").objectReferenceValue = collider;
            ray.FindProperty("directWorldCanvas").boolValue = true;
            ray.FindProperty("occlusionMask").intValue = 1; // Existing physical world and parts use Default.
            ray.ApplyModifiedPropertiesWithoutUndo();
            binding.FindProperty("graphicRaycaster").objectReferenceValue = raycaster;
            binding.ApplyModifiedPropertiesWithoutUndo();

            Layout((TMP_Text)binding.FindProperty("title").objectReferenceValue, new Vector2(0, -20), new Vector2(1120, 48));
            Layout((TMP_Text)binding.FindProperty("progress").objectReferenceValue, new Vector2(0, -76), new Vector2(1120, 34));
            Layout((TMP_Text)binding.FindProperty("body").objectReferenceValue, new Vector2(0, -128), new Vector2(1120, 240));
            var actions = (RectTransform)binding.FindProperty("completionActions").objectReferenceValue;
            actions.sizeDelta = new Vector2(1120, 80);
            foreach (var name in new[] { "Finish", "Repeat" })
            {
                var button = (RectTransform)actions.Find(name);
                button.sizeDelta = new Vector2(550, 80);
                button.anchoredPosition = new Vector2(name == "Finish" ? -285 : 285, 0);
                FillLabel(button);
            }
            var offer = (RectTransform)binding.FindProperty("customizationOffer").objectReferenceValue;
            offer.sizeDelta = new Vector2(1120, 180);
            Layout(offer.Find("Message").GetComponent<TMP_Text>(), Vector2.zero, new Vector2(1080, 80));
            foreach (var name in new[] { "Begin", "Skip" })
            {
                var button = (RectTransform)offer.Find(name);
                button.sizeDelta = new Vector2(550, 72);
                button.anchoredPosition = new Vector2(name == "Begin" ? -285 : 285, -100);
                FillLabel(button);
            }
            var grab = panel.GetComponent<XRGrabInteractable>();
            var strip = (RectTransform)panel.Find("Panel grip bar");
            var original = strip.GetComponent<BoxCollider>();
            if (original != null) UnityEngine.Object.DestroyImmediate(original);
            foreach (var child in strip.Cast<Transform>().Where(t => t.name.StartsWith("Grip collider ")).ToArray())
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            grab.colliders.Clear();
            float width = strip.rect.width;
            for (int i = 0; i < 8; i++)
            {
                var from = new Vector3(Mathf.Lerp(-width / 2, width / 2, i / 8f), 0, 0);
                var to = new Vector3(Mathf.Lerp(-width / 2, width / 2, (i + 1) / 8f), 0, 0);
                from.z = curve.Depth(from.x); to.z = curve.Depth(to.x);
                var handle = new GameObject("Grip collider " + i); handle.transform.SetParent(strip, false);
                handle.transform.localPosition = (from + to) / 2;
                handle.transform.localRotation = Quaternion.LookRotation(Vector3.Cross((to - from).normalized, Vector3.up), Vector3.up);
                var box = handle.AddComponent<BoxCollider>();
                box.size = new Vector3((to - from).magnitude + 1, strip.rect.height, 35);
                box.isTrigger = false; // Match the working drone panel: NearFar sphere casts ignore triggers.
                grab.colliders.Add(box);
            }
            foreach (var graphic in panel.GetComponentsInChildren<Graphic>(true))
                if (graphic is not TMP_Text && graphic.GetComponent<CurvedPanelMeshEffect>() == null)
                    graphic.gameObject.AddComponent<CurvedPanelMeshEffect>();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void Layout(TMP_Text text, Vector2 position, Vector2 size)
    {
        text.rectTransform.anchoredPosition = position;
        text.rectTransform.sizeDelta = size;
        text.textWrappingMode = TextWrappingModes.Normal;
    }

    private static void FillLabel(RectTransform button)
    {
        var label = button.GetComponentInChildren<TMP_Text>(true).rectTransform;
        label.anchorMin = label.anchorMax = new Vector2(.5f, .5f);
        label.pivot = new Vector2(.5f, .5f);
        label.anchoredPosition = Vector2.zero;
        label.sizeDelta = button.sizeDelta - new Vector2(20, 8);
    }
}
#endif
