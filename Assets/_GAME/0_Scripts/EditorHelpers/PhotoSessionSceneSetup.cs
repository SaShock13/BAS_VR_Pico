#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Zenject;
using Object = UnityEngine.Object;

public static class PhotoSessionSceneSetup
{
    [MenuItem("Tools/BAS VR/Set up Photo Session")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        EnsureLayer();
        var original = SceneManager.GetActiveScene();
        var source = SceneManager.GetSceneByPath(MenuNavigationService.ConstructorScenePath);
        bool openedSource = !source.isLoaded;
        if (openedSource) source = EditorSceneManager.OpenScene(MenuNavigationService.ConstructorScenePath, OpenSceneMode.Additive);
        Scene photo = default;
        try
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(PhotoSessionService.ScenePath) == null)
            {
                photo = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(photo);
                foreach (string name in new[] { "EventSystem", "XRInteractionManager" })
                {
                    var sourceRoot = source.GetRootGameObjects().Single(r => r.name == name);
                    var clone = Object.Instantiate(sourceRoot);
                    clone.name = name;
                    SceneManager.MoveGameObjectToScene(clone, photo);
                }
                var origin = source.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).Single();
                var rig = Object.Instantiate(origin.transform.root.gameObject);
                rig.name = origin.transform.root.name;
                SceneManager.MoveGameObjectToScene(rig, photo);
                if (PrefabUtility.IsPartOfPrefabInstance(rig)) PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var menu = rig.GetComponentInChildren<LeftHandMenu>(true);
                InputActionReference menuInput = menu != null
                    ? (InputActionReference)new SerializedObject(menu).FindProperty("leftHandMenuAction").objectReferenceValue : null;
                foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null && behaviour.GetType().Assembly == typeof(PhotoStudioView).Assembly &&
                        behaviour is not XRSceneEntryPose && behaviour is not NearGrabControllerVisual && behaviour is not CurvedScreenCurveVisual)
                        Object.DestroyImmediate(behaviour);
                foreach (var canvas in rig.GetComponentsInChildren<Canvas>(true))
                    if (canvas != null) Object.DestroyImmediate(canvas.gameObject);
                foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null && behaviour.GetType().Namespace?.Contains(".Locomotion") == true) behaviour.enabled = false;
                var manager = photo.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>(true)).Single();
                foreach (var interactor in rig.GetComponentsInChildren<XRBaseInteractor>(true)) interactor.interactionManager = manager;
                var player = rig.GetComponentInChildren<XROrigin>(true);
                player.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var camera = player.Camera;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData))
                { cameraData.renderPostProcessing = false; cameraData.renderShadows = false; }
                var workspace = new GameObject("Photo studio", typeof(PhotoStudioView));
                var serialized = new SerializedObject(workspace.GetComponent<PhotoStudioView>());
                serialized.FindProperty("playerCamera").objectReferenceValue = camera;
                serialized.FindProperty("menuAction").objectReferenceValue = menuInput;
                const string materialPath = "Assets/_GAME/Resources/Materials/PhotoHandle.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (material == null)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                    AssetDatabase.CreateAsset(material, materialPath);
                }
                serialized.FindProperty("handleMaterial").objectReferenceValue = material;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var contextRoot = new GameObject("Photo session context");
                var context = contextRoot.AddComponent<SceneContext>();
                var logger = contextRoot.AddComponent<LoggerInstaller>();
                var events = contextRoot.AddComponent<EventBusInstaller>();
                var settings = new SerializedObject(events);
                settings.FindProperty("installPhotoStudio").boolValue = true;
                settings.ApplyModifiedPropertiesWithoutUndo();
                context.Installers = new MonoInstaller[] { logger, events };
                RenderSettings.skybox = null;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.black;
                RenderSettings.ambientIntensity = 0;
                RenderSettings.fog = false;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                EditorSceneManager.SaveScene(photo, PhotoSessionService.ScenePath);
            }
            AddAssemblyEntry(source);
            EditorSceneManager.SaveScene(source);
        }
        finally
        {
            if (photo.IsValid() && photo.isLoaded) EditorSceneManager.CloseScene(photo, true);
            if (openedSource) EditorSceneManager.CloseScene(source, true);
            if (original.IsValid() && original.isLoaded) SceneManager.SetActiveScene(original);
        }
        var hangar = SceneManager.GetSceneByPath("Assets/Scenes/HangarScene.unity");
        bool openedHangar = !hangar.isLoaded;
        if (openedHangar) hangar = EditorSceneManager.OpenScene("Assets/Scenes/HangarScene.unity", OpenSceneMode.Additive);
        try
        {
            var panel = hangar.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GarageDronePanel>(true)).Single();
            if (panel.transform.Find("PhotoSession") == null)
            {
                var template = panel.GetComponentsInChildren<Button>(true).Single(b => b.name == "ReturnDrone");
                CreateEntry(template, panel.transform, new Vector2(0, -1.15f), new Vector2(8.5f, 1.03f));
                EditorSceneManager.SaveScene(hangar);
            }
        }
        finally { if (openedHangar) EditorSceneManager.CloseScene(hangar, true); }
        if (!EditorBuildSettings.scenes.Any(s => s.path == PhotoSessionService.ScenePath))
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(new[] { new EditorBuildSettingsScene(PhotoSessionService.ScenePath, true) }).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("Photo session scene and entry buttons created.");
    }

    [MenuItem("Tools/BAS VR/Photo Session/Move entries to drone panels")]
    public static void MoveEntriesToDronePanels()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        foreach (var path in new[] { MenuNavigationService.ConstructorScenePath, "Assets/Scenes/HangarScene.unity" })
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.IsValid() || !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (path == MenuNavigationService.ConstructorScenePath) AddAssemblyEntry(scene);
                else
                {
                    var panel = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GarageDronePanel>(true)).Single();
                    if (panel.transform.Find("PhotoSession") == null)
                        CreateEntry(panel.GetComponentsInChildren<Button>(true).Single(b => b.name == "ReturnDrone"),
                            panel.transform, new Vector2(0, -1.15f), new Vector2(8.5f, 1.03f));
                }
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
    }

    private static void AddAssemblyEntry(Scene scene)
    {
        var menu = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AssemblySettingsMenuView>(true)).Single();
        var settings = new SerializedObject(menu);
        var controls = settings.FindProperty("mainControls");
        var kept = new System.Collections.Generic.List<GameObject>();
        for (int i = 0; i < controls.arraySize; i++)
        {
            var control = controls.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
            if (control != null && control.GetComponent<PhotoSessionEntryView>() == null) kept.Add(control);
        }
        controls.arraySize = kept.Count;
        for (int i = 0; i < kept.Count; i++) controls.GetArrayElementAtIndex(i).objectReferenceValue = kept[i];
        settings.ApplyModifiedPropertiesWithoutUndo();
        foreach (var old in menu.GetComponentsInChildren<PhotoSessionEntryView>(true))
            Undo.DestroyObjectImmediate(old.gameObject);
        var quit = menu.GetComponentsInChildren<Button>(true).Single(b => b.name == "QuitGame");
        var rect = (RectTransform)quit.transform;
        rect.anchoredPosition = new Vector2(0, -280);
        rect.sizeDelta = new Vector2(650, 56);
        foreach (var panel in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DronePanelUI>(true)))
        {
            var template = panel.GetComponentsInChildren<Button>(true).SingleOrDefault(b => b.name == "SendToGarage");
            if (template == null || template.transform.parent.Find("PhotoSession") != null) continue;
            CreateEntry(template, template.transform.parent, new Vector2(.55f, -6.15f), new Vector2(7.7f, 1.05f));
        }
    }

    private static Button CreateEntry(Button template, Transform parent, Vector2 position, Vector2 size)
    {
        var button = Object.Instantiate(template, parent, false);
        button.name = "PhotoSession";
        button.onClick = new Button.ButtonClickedEvent();
        var rect = (RectTransform)button.transform;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var label = button.GetComponentInChildren<TMP_Text>(true);
        LocalizedGameText.Set(label, "Фотосессия");
        if (button.TryGetComponent<MenuTooltip>(out var tooltip)) tooltip.Configure("Открыть выбранный дрон в фотостудии.");
        button.gameObject.AddComponent<PhotoSessionEntryView>();
        return button;
    }

    private static void EnsureLayer()
    {
        if (LayerMask.NameToLayer("PhotoDrone") >= 0) return;
        var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = settings.FindProperty("layers");
        for (int i = 31; i >= 8; i--)
            if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue))
            { layers.GetArrayElementAtIndex(i).stringValue = "PhotoDrone"; settings.ApplyModifiedPropertiesWithoutUndo(); return; }
        throw new InvalidOperationException("Нет свободного слоя для PhotoDrone.");
    }
}
#endif
