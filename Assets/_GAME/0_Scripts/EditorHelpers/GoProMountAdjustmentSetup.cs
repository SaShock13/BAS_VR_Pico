#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class GoProMountAdjustmentSetup
{
    public const string PanelPath = "Assets/_GAME/Prefabs/UI/StatsCanvas.prefab";

    [MenuItem("Tools/BAS VR/Setup GoPro Mount Adjustment")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            throw new InvalidOperationException("Exit Play Mode and Prefab Mode before setup.");
        GoProPartsSetup.Run();
        var active = SceneManager.GetActiveScene();
        try
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.IsValid() || !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    bool changed = false;
                    foreach (var root in scene.GetRootGameObjects())
                    foreach (var panel in root.GetComponentsInChildren<PartPanelUI>(true))
                    {
                        if (panel.GetComponent<CameraMountAdjustmentView>() != null ||
                            new SerializedObject(panel).FindProperty("panel").objectReferenceValue == null) continue;
                        BuildPanel(panel); changed = true;
                    }
                    if (changed) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
            AssetDatabase.SaveAssets();
        }
        finally { if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active); }
        Debug.Log("GoPro adjustment installed: fixed lower mesh, 35mm hinge pivot, moving upper mesh/socket, buttons and two XR rotation handles.");
    }

    private static void BuildPanel(PartPanelUI panel)
    {
            var owner = panel.gameObject.AddComponent<CameraMountAdjustmentView>();
            var content = (GameObject)new SerializedObject(panel).FindProperty("panel").objectReferenceValue;
            var wrapper = Rect("CameraMountAdjustment", content.transform, new Vector2(19.2f, 7.85f), new Vector2(.4f, -.1f));
            wrapper.pivot = new Vector2(0, 1);
            var fitting = Rect("FittingContent", wrapper, new Vector2(19.2f, 7f), Vector2.zero);
            fitting.pivot = new Vector2(0, 1);
            fitting.gameObject.AddComponent<Image>().color = new Color(.025f, .045f, .06f, 1);
            Label(fitting, "Крепление GoPro • поворот и наклон", new Vector2(9.6f, -.55f), new Vector2(18, .8f), .5f);
            var values = Label(fitting, "Поворот 0° • Наклон 0°", new Vector2(9.6f, -1.35f), new Vector2(18, .7f), .45f);
            Button(fitting, "Поворот −5°", new Vector2(3.3f, -2.5f), owner.YawMinus);
            Button(fitting, "Поворот +5°", new Vector2(9.6f, -2.5f), owner.YawPlus);
            Button(fitting, "Сброс углов", new Vector2(15.9f, -2.5f), owner.ResetAngles);
            Button(fitting, "Наклон −5°", new Vector2(3.3f, -3.8f), owner.TiltMinus);
            Button(fitting, "Наклон +5°", new Vector2(9.6f, -3.8f), owner.TiltPlus);
            var toggle = Button(fitting, "Ручки: выкл.", new Vector2(15.9f, -3.8f), owner.ToggleGizmo);
            Label(fitting, "Зелёная дуга — поворот. Красная — наклон ±60°.\nВерхняя площадка движется вместе с камерой.",
                new Vector2(9.6f, -5.6f), new Vector2(18, 1.4f), .4f);
            Button(wrapper, "Углы / свойства", new Vector2(15.9f, -7.25f), owner.ToggleProperties);
            var gizmo = new GameObject("GoProRotationGizmo").transform;
            gizmo.SetParent(panel.transform, false);
            var handles = new CameraMountRotationHandle[2];
            int layer = AssetDatabase.LoadAssetAtPath<GameObject>(GoProPartsSetup.PrefabFolder + "/GoPro_Mount.prefab").layer;
            for (int axis = 0; axis < 2; axis++)
            {
                var handle = new GameObject(axis == 0 ? "Yaw_Green" : "Tilt_Red", typeof(MeshFilter), typeof(MeshRenderer));
                handle.transform.SetParent(gizmo, false); handle.layer = layer;
                handle.GetComponent<MeshFilter>().sharedMesh = ArcMesh(axis);
                var renderer = handle.GetComponent<MeshRenderer>(); renderer.sharedMaterial = HandleMaterial(axis);
                renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                handles[axis] = handle.AddComponent<CameraMountRotationHandle>();
                handles[axis].interactionLayers = 1;
                handles[axis].colliders.Clear();
                for (int i = 0; i <= 12; i++)
                {
                    var sphere = handle.AddComponent<SphereCollider>();
                    sphere.center = ArcPoint(axis, Mathf.Lerp(-40f, 200f, i / 12f), .065f);
                    sphere.radius = .012f;
                    handles[axis].colliders.Add(sphere);
                }
                var data = new SerializedObject(handles[axis]); data.FindProperty("axis").intValue = axis;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            var setup = new SerializedObject(owner);
            setup.FindProperty("controls").objectReferenceValue = wrapper.gameObject;
            setup.FindProperty("fittingContent").objectReferenceValue = fitting.gameObject;
            setup.FindProperty("values").objectReferenceValue = values;
            setup.FindProperty("gizmoLabel").objectReferenceValue = toggle.GetComponentInChildren<TMP_Text>();
            setup.FindProperty("gizmo").objectReferenceValue = gizmo;
            var array = setup.FindProperty("handles"); array.arraySize = 2;
            for (int i = 0; i < 2; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = handles[i];
            var sections = new List<GameObject>();
            foreach (string name in new[] { "InfoPanel", "AdjustmentPanel" })
            {
                var section = content.transform.Find(name); if (section != null) sections.Add(section.gameObject);
            }
            var standard = setup.FindProperty("standardSections"); standard.arraySize = sections.Count;
            for (int i = 0; i < sections.Count; i++) standard.GetArrayElementAtIndex(i).objectReferenceValue = sections[i];
            setup.ApplyModifiedPropertiesWithoutUndo();
            wrapper.gameObject.SetActive(false); gizmo.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
    }

    private static Vector3 ArcPoint(int axis, float degrees, float radius)
    {
        float angle = degrees * Mathf.Deg2Rad;
        return axis == 0 ? new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius :
            new Vector3(0, Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
    }
    private static Mesh ArcMesh(int axis)
    {
        string path = GoProPartsSetup.PrefabFolder + "/RotationHandle_" + axis + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (mesh != null) return mesh;
        var vertices = new List<Vector3>(); var triangles = new List<int>();
        const int steps = 32;
        for (int i = 0; i <= steps; i++)
        {
            float angle = Mathf.Lerp(-40, 200, i / (float)steps);
            vertices.Add(ArcPoint(axis, angle, .0625f)); vertices.Add(ArcPoint(axis, angle, .0675f));
            if (i == 0) continue;
            int a = (i - 1) * 2;
            triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
        }
        int n = vertices.Count;
        vertices.Add(ArcPoint(axis, 194, .056f)); vertices.Add(ArcPoint(axis, 194, .074f)); vertices.Add(ArcPoint(axis, 211, .065f));
        triangles.AddRange(new[] { n, n + 1, n + 2 });
        mesh = new Mesh { name = "GoProRotationArc_" + axis };
        mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path); return mesh;
    }
    private static Material HandleMaterial(int axis)
    {
        string path = GoProPartsSetup.PrefabFolder + "/RotationHandle_" + axis + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path); if (material != null) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetColor("_BaseColor", axis == 0 ? new Color(.15f, .9f, .25f) : new Color(.95f, .12f, .08f));
        material.SetFloat("_Cull", 0);
        AssetDatabase.CreateAsset(material, path); return material;
    }
    private static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.layer = 5;
        var t = (RectTransform)go.transform; t.SetParent(parent, false);
        t.anchorMin = t.anchorMax = new Vector2(0, 1); t.sizeDelta = size; t.anchoredPosition = position;
        return t;
    }
    private static TMP_Text Label(Transform parent, string text, Vector2 position, Vector2 size, float fontSize)
    {
        var rect = Rect(text, parent, size, position);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_GAME/Art/MainMenu/AssemblyProjectFont.asset");
        label.text = text; label.fontSize = fontSize; label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        return label;
    }
    private static Button Button(Transform parent, string text, Vector2 position, UnityAction action)
    {
        var rect = Rect(text, parent, new Vector2(5.8f, 1.05f), position);
        var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(.08f, .16f, .2f, 1);
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        UnityEventTools.AddPersistentListener(button.onClick, action);
        var label = Label(rect, text, Vector2.zero, new Vector2(5.6f, .95f), .43f);
        var lr = (RectTransform)label.transform; lr.anchorMin = lr.anchorMax = new Vector2(.5f, .5f); lr.anchoredPosition = Vector2.zero;
        return button;
    }
}
#endif
