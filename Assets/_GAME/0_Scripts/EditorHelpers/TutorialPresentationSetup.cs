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
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class TutorialPresentationSetup
{
    [MenuItem("Tools/BAS VR/UI/Configure movable tutorials and menu theme")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        ConfigurePanel();
        const string flightMenu = "Assets/_GAME/Prefabs/UI/FlightMenu.prefab";
        var prefab = PrefabUtility.LoadPrefabContents(flightMenu);
        try { StyleTutorialMenus(prefab); PrefabUtility.SaveAsPrefabAsset(prefab, flightMenu); }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
        foreach (var path in new[] { "Assets/Scenes/BootMenu.unity",
                     "Assets/Scenes/ConstructorScene/AssemblyCoreScene.unity", "Assets/Scenes/FlightScenes/FlightCoreScene.unity" })
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects()) StyleTutorialMenus(root);
                if (path.Contains("AssemblyCoreScene"))
                {
                    var roots = scene.GetRootGameObjects();
                    var drone = roots.SelectMany(r => r.GetComponentsInChildren<DronePanelUI>(true))
                        .Single(p => p.name == "Curved Drone Screen Alyx");
                    var tutorial = roots.SelectMany(r => r.GetComponentsInChildren<TutorialMissionPanel>(true)).Single();
                    var binding = new SerializedObject(tutorial);
                    binding.FindProperty("assemblyDroneSurface").objectReferenceValue = drone.transform.Find("Surface").GetComponent<MeshFilter>();
                    binding.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(tutorial);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
        AssetDatabase.SaveAssets();
        CurvedTutorialPanelSetup.Run();
    }

    private static void ConfigurePanel()
    {
        const string path = "Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var view = root.GetComponent<TutorialMissionPanel>();
            var binding = new SerializedObject(view);
            var panel = (RectTransform)binding.FindProperty("panel").objectReferenceValue;
            if (!panel.TryGetComponent<Rigidbody>(out var body)) body = panel.gameObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            var grab = panel.GetComponent<XRGrabInteractable>() ?? panel.gameObject.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true;
            grab.matchAttachRotation = true;
            grab.snapToColliderVolume = true;
            grab.attachEaseInTime = 0;
            grab.trackScale = false;
            grab.selectMode = InteractableSelectMode.Single;
            grab.retainTransformParent = true;
            var movable = panel.GetComponent<MovablePanelView>() ?? panel.gameObject.AddComponent<MovablePanelView>();
            var strip = Rect(panel, "Panel grip bar", new Vector2(0, -44), new Vector2(670, 52));
            strip.anchorMin = strip.anchorMax = new Vector2(.5f, 0);
            var fill = strip.GetComponent<Image>() ?? strip.gameObject.AddComponent<Image>();
            fill.color = AmberUiTheme.Surface;
            fill.raycastTarget = false;
            var label = Rect(strip, "Label", Vector2.zero, new Vector2(650, 48));
            var text = label.GetComponent<TextMeshProUGUI>() ?? label.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = ((TMP_Text)binding.FindProperty("body").objectReferenceValue).font;
            text.text = "Захвати, чтобы переместить";
            text.fontSize = 24;
            text.color = AmberUiTheme.Text;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            if (!strip.TryGetComponent<BoxCollider>(out var collider)) collider = strip.gameObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(670, 52, 35);
            collider.isTrigger = true;
            grab.colliders.Clear(); grab.colliders.Add(collider);
            var tooltip = strip.GetComponent<MenuTooltip>() ?? strip.gameObject.AddComponent<MenuTooltip>();
            tooltip.Configure("Захвати боковой кнопкой Grip, чтобы переместить панель", .7f);
            var home = new SerializedObject(movable);
            home.FindProperty("grab").objectReferenceValue = grab;
            home.FindProperty("body").objectReferenceValue = body;
            home.FindProperty("defaultParent").objectReferenceValue = panel.parent;
            home.FindProperty("defaultPosition").vector3Value = panel.localPosition;
            home.FindProperty("defaultRotation").quaternionValue = panel.localRotation;
            home.FindProperty("defaultScale").vector3Value = panel.localScale;
            home.FindProperty("gripTooltip").objectReferenceValue = tooltip;
            home.ApplyModifiedPropertiesWithoutUndo();
            var reset = Rect(panel, "Reset panel position", new Vector2(380, -44), new Vector2(52, 52));
            reset.anchorMin = reset.anchorMax = new Vector2(.5f, 0);
            var image = reset.GetComponent<Image>() ?? reset.gameObject.AddComponent<Image>();
            var button = reset.GetComponent<Button>() ?? reset.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            if (button.onClick.GetPersistentEventCount() == 0) UnityEventTools.AddPersistentListener(button.onClick, movable.ResetPosition);
            AmberUiTheme.StyleControl(button);
            var icon = Rect(reset, "Icon", Vector2.zero, new Vector2(42, 42));
            var graphic = icon.GetComponent<PanelResetIcon>() ?? icon.gameObject.AddComponent<PanelResetIcon>();
            graphic.color = AmberUiTheme.Gold; graphic.raycastTarget = false;
            binding.FindProperty("movable").objectReferenceValue = movable;
            binding.FindProperty("finishAction").objectReferenceValue = panel.Find("CompletionActions/Finish");
            binding.FindProperty("repeatAction").objectReferenceValue = panel.Find("CompletionActions/Repeat").gameObject;
            binding.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
    {
        var rect = parent.Find(name) as RectTransform;
        if (rect == null)
        {
            rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
        }
        rect.gameObject.layer = 0;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static void StyleTutorialMenus(GameObject root)
    {
        foreach (var menu in root.GetComponentsInChildren<TutorialMenuView>(true))
        {
            foreach (var text in menu.GetComponentsInChildren<TMP_Text>(true)) text.color = AmberUiTheme.Text;
            var controls = menu.GetComponentsInChildren<Selectable>(true);
            foreach (var image in menu.GetComponentsInChildren<Image>(true))
            {
                if (image.color.a < .01f || controls.Any(c => c.targetGraphic == image)) continue;
                image.color = image.name.Contains("Arrow") || image.name.Contains("Checkmark")
                    ? AmberUiTheme.Gold : AmberUiTheme.Surface;
            }
            foreach (var control in controls) AmberUiTheme.StyleControl(control);
            foreach (var button in menu.GetComponentsInChildren<Button>(true)) Rule(button);
        }
        foreach (var entry in root.GetComponentsInChildren<Button>(true))
        {
            var label = entry.GetComponentInChildren<TMP_Text>(true);
            if (label == null || label.text.Trim() != "Обучение") continue;
            AmberUiTheme.StyleControl(entry);
            label.color = AmberUiTheme.Text;
            Rule(entry);
        }
    }

    private static void Rule(Button button)
    {
        var rect = Rect(button.transform, "Amber row rule", Vector2.zero, Vector2.zero);
        rect.anchorMin = new Vector2(.04f, 0);
        rect.anchorMax = new Vector2(.96f, 0);
        rect.sizeDelta = new Vector2(0, 2);
        // Menu descendants stay on their original offscreen/world canvas layer.
        rect.gameObject.layer = button.gameObject.layer;
        var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();
        image.color = new Color(.875f, .667f, .306f, .627f);
        image.raycastTarget = false;
    }
}
#endif
