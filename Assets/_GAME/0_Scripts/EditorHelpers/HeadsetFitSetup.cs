#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class HeadsetFitSetup
{
    [MenuItem("Tools/BAS VR/Set Up Startup Headset Fit")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first");
        const string path = "Assets/Scenes/BootMenu.unity";
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        var menu = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<StartMenu>(true)).Single();
        var parent = menu.transform;
        var projects = (RectTransform)parent.Find("AssemblyProjects");
        if (parent.Find("HeadsetFit") != null) throw new InvalidOperationException("Headset fit already configured");
        var group = projects.GetComponent<CanvasGroup>();
        if (group == null) group = Undo.AddComponent<CanvasGroup>(projects.gameObject);

        var panel = Rect("HeadsetFit", parent, Vector2.zero, new Vector2(800, 850));
        panel.localScale = projects.localScale;
        panel.localPosition = projects.localPosition + new Vector3(0, 0, -.03f);
        panel.gameObject.AddComponent<Image>().color = new Color(.018f, .026f, .035f, 1);
        Label("Heading", panel, "Проверка чёткости", new Vector2(0, 350), new Vector2(720, 65), 38);
        var target = Rect("ClarityTarget", panel, new Vector2(0, 140), new Vector2(300, 300)).gameObject.AddComponent<HeadsetFitTarget>();
        target.color = new Color(.9f, .94f, .96f, 1);
        target.raycastTarget = false;
        Label("Instruction", panel,
            "Настройте посадку шлема на голове, чтобы изображение было чётким.\n\nЕсли изображение по-прежнему размыто, рекомендуем настроить межзрачковое расстояние в системном меню вашего шлема.",
            new Vector2(0, -135), new Vector2(710, 245), 29);
        var buttonRect = Rect("Ready", panel, new Vector2(0, -340), new Vector2(400, 85));
        var image = buttonRect.gameObject.AddComponent<Image>();
        image.color = new Color(.09f, .22f, .28f, 1);
        var button = buttonRect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Label("Label", buttonRect, "Готово", Vector2.zero, new Vector2(380, 75), 34);
        var view = Undo.AddComponent<HeadsetFitView>(menu.gameObject);
        var binding = new SerializedObject(view);
        binding.FindProperty("panel").objectReferenceValue = panel.gameObject;
        binding.FindProperty("menu").objectReferenceValue = group;
        binding.FindProperty("ready").objectReferenceValue = button;
        binding.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        if (opened) EditorSceneManager.CloseScene(scene, true);
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Add startup headset fit");
        go.layer = 5;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static void Label(string name, Transform parent, string value, Vector2 position, Vector2 size, float fontSize)
    {
        var label = Rect(name, parent, position, size).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_GAME/Art/MainMenu/AssemblyProjectFont.asset");
        label.text = value;
        label.fontSize = fontSize;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(.92f, .95f, .97f, 1);
        label.raycastTarget = false;
    }
}
#endif
