#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ValidationSettingsSetup
{
    [MenuItem("Tools/BAS VR/Validation/Set Up Settings Page")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run in Edit Mode.");
        foreach (var path in new[] { "Assets/Scenes/BootMenu.unity",
            MenuNavigationService.ConstructorScenePath, "Assets/Scenes/FlightScenes/FlightCoreScene.unity" })
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (var view in scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<GraphicsSettingsPageView>(true)))
                    Build(view);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path);
                Debug.Log("Validation settings ready in " + path);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }

    private static void Build(GraphicsSettingsPageView view)
    {
        var data = new SerializedObject(view);
        if (data.FindProperty("validationPage").objectReferenceValue != null) return;
        var controls = data.FindProperty("settingsControls");
        var buttons = Enumerable.Range(0, controls.arraySize)
            .Select(i => controls.GetArrayElementAtIndex(i).objectReferenceValue as GameObject)
            .Where(item => item != null).ToList();
        var back = buttons.FirstOrDefault(item =>
            (item.name.IndexOf("Back", StringComparison.OrdinalIgnoreCase) >= 0 || item.name == "Cancel" || item.name == "Назад") && item.GetComponent<Button>() != null);
        if (back == null)
            throw new InvalidOperationException("Settings back button missing in " + view.gameObject.scene.path +
                ": " + string.Join(", ", buttons.Select(item => item.name)));
        var graphics = (GameObject)data.FindProperty("graphicsPage").objectReferenceValue;
        var template = graphics.GetComponentInChildren<Toggle>(true);
        if (template == null) throw new InvalidOperationException("Graphics toggle template missing.");
        var parent = back.transform.parent;
        var mode = parent.GetComponentInChildren<DroneValidationModeView>(true);

        var page = new GameObject("ValidationPage", typeof(RectTransform));
        page.transform.SetParent(parent, false);
        var pageRect = (RectTransform)page.transform;
        pageRect.sizeDelta = new Vector2(740, 450);
        page.SetActive(false);

        var heading = UnityEngine.Object.Instantiate(back.GetComponentInChildren<TMP_Text>(true), page.transform, false);
        heading.name = "Title";
        heading.text = "Валидация";
        heading.raycastTarget = false;
        Place((RectTransform)heading.transform, 150, new Vector2(720, 65));

        var full = Toggle(template, page.transform, "FullValidation", "Полная валидация", 55);
        var geometry = Toggle(template, page.transform, "GeometryValidation", "Проверять пересечение геометрии", -35);
        var binding = page.AddComponent<ValidationSettingsPageView>();
        var bindingData = new SerializedObject(binding);
        bindingData.FindProperty("fullValidation").objectReferenceValue = full;
        bindingData.FindProperty("geometryValidation").objectReferenceValue = geometry;
        bindingData.ApplyModifiedPropertiesWithoutUndo();

        var pageBack = UnityEngine.Object.Instantiate(back, page.transform, false);
        pageBack.name = "Back";
        pageBack.GetComponentInChildren<TMP_Text>(true).text = "Назад";
        Place((RectTransform)pageBack.transform, -160, new Vector2(650, 55));
        var backButton = pageBack.GetComponent<Button>();
        backButton.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(backButton.onClick, view.CloseValidation);
        pageBack.SetActive(true);

        GameObject entry;
        if (mode != null)
        {
            entry = mode.gameObject;
            UnityEngine.Object.DestroyImmediate(mode);
            entry.transform.SetParent(parent, false);
        }
        else entry = UnityEngine.Object.Instantiate(back, parent, false);
        entry.name = "Validation";
        entry.GetComponentInChildren<TMP_Text>(true).text = "Валидация";
        var entryButton = entry.GetComponent<Button>();
        entryButton.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(entryButton.onClick, view.OpenValidation);
        entry.SetActive(true);

        // Keep the entire settings list within its current vertical range.
        var positions = buttons.Select(item => ((RectTransform)item.transform).anchoredPosition.y).ToArray();
        float top = positions.Max();
        float bottom = positions.Min();
        var ordered = buttons.OrderByDescending(item => ((RectTransform)item.transform).anchoredPosition.y).ToList();
        ordered.Insert(Mathf.Max(0, ordered.Count - 1), entry);
        float spacing = (top - bottom) / ordered.Count; // Leave one row for the runtime controller choice.
        for (int i = 0; i < ordered.Count; i++)
            Place((RectTransform)ordered[i].transform, top - spacing * i, new Vector2(650, Mathf.Min(46, spacing - 4)));
        data.FindProperty("controllerChoiceY").floatValue = bottom - spacing;
        controls.arraySize = ordered.Count;
        for (int i = 0; i < ordered.Count; i++)
            controls.GetArrayElementAtIndex(i).objectReferenceValue = ordered[i];
        data.FindProperty("validationPage").objectReferenceValue = page;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Toggle Toggle(Toggle template, Transform parent, string name, string title, float y)
    {
        var toggle = UnityEngine.Object.Instantiate(template, parent, false);
        toggle.name = name;
        toggle.group = null;
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.GetComponentInChildren<TMP_Text>(true).text = title;
        Place((RectTransform)toggle.transform, y, new Vector2(720, 65));
        toggle.gameObject.SetActive(true);
        return toggle;
    }

    private static void Place(RectTransform rect, float y, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(0, y);
        rect.sizeDelta = size;
    }
}
#endif
