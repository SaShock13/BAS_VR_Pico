#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class BodyAndFlightMenuLayoutSetup
{
    public static void ConfigureBody(BodyCustomizationView view)
    {
        var binding = new SerializedObject(view);
        var wrapper = ((GameObject)binding.FindProperty("controls").objectReferenceValue).transform;
        var content = ((GameObject)binding.FindProperty("content").objectReferenceValue).transform;
        foreach (var button in wrapper.GetComponentsInChildren<Button>(true))
        {
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentTarget(i) != view) continue;
                var method = button.onClick.GetPersistentMethodName(i);
                if (method == nameof(BodyCustomizationView.ResetCurrent) || method == nameof(BodyCustomizationView.ToggleGizmo))
                {
                    Undo.SetTransformParent(button.transform, content, "Group body form controls");
                    ((RectTransform)button.transform).anchoredPosition = new Vector2(method == nameof(BodyCustomizationView.ResetCurrent) ? 3.3f : 9.6f, -7.2f);
                }
                if (method == nameof(BodyCustomizationView.ToggleProperties))
                {
                    var rect = (RectTransform)button.transform;
                    Undo.RecordObject(rect, "Move body editor switch");
                    rect.anchoredPosition = new Vector2(16.2f, -8.625f); rect.sizeDelta = new Vector2(6, 1.15f);
                    var label = button.GetComponentInChildren<TMP_Text>(true);
                    var lr = (RectTransform)label.transform;
                    lr.anchoredPosition = new Vector2(3, -.575f); lr.sizeDelta = new Vector2(5.7f, 1.09f);
                }
            }
        }
        ((RectTransform)content).sizeDelta = new Vector2(19.2f, 7.85f);
        var parent = wrapper.parent;
        foreach (var name in new[] { "DuplicatePartButton", "DeletePartButton" })
        {
            var rect = (RectTransform)parent.Find(name);
            Undo.RecordObject(rect, "Fit body footer controls");
            rect.anchoredPosition = new Vector2(name == "DuplicatePartButton" ? .4f : 7f, -8.15f);
            rect.sizeDelta = new Vector2(6, 1.15f);
            var label = rect.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.enableAutoSizing = true; label.fontSizeMin = .25f;
                var lr = (RectTransform)label.transform;
                lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
                lr.offsetMin = lr.offsetMax = Vector2.zero;
            }
        }
    }

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var original = SceneManager.GetActiveScene();
        foreach (var name in new[] { "ConstructorScene", "FlightCoreScene" })
        {
            var path = "Assets/Scenes/" + name + ".unity";
            var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (name == "ConstructorScene")
                    foreach (var view in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BodyCustomizationView>(true))) ConfigureBody(view);
                else
                    foreach (var menu in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FlightMenuView>(true))) QuitGameMenuSetup.ConfigureFlightMenu(menu);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
        const string prefabPath = "Assets/_GAME/Prefabs/UI/FlightMenu.prefab";
        var prefab = PrefabUtility.LoadPrefabContents(prefabPath);
        try { QuitGameMenuSetup.ConfigureFlightMenu(prefab.GetComponentInChildren<FlightMenuView>(true)); PrefabUtility.SaveAsPrefabAsset(prefab, prefabPath); }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
        if (original.isLoaded) SceneManager.SetActiveScene(original);
        AssetDatabase.SaveAssets();
    }
}
#endif
