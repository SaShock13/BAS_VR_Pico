#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class MissionButtonHintsSetup
{
    private const string Core = "Assets/Scenes/ConstructorScene/AssemblyCoreScene.unity";
    private const string Flight = "Assets/Scenes/FlightScenes/FlightCoreScene.unity";
    private const string InputPath = "Assets/_GAME/Art/ControllerHints/MissionHintActions.inputactions";

    [MenuItem("Tools/BAS VR/Configure Mission Button Hints")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Configure hints outside Play Mode.");
        BuildProfiles();
        ConfigureMissions();
        ConfigureScene(Core, false);
        ConfigureScene(Flight, true);
        ConfigurePrefab("Assets/_GAME/Prefabs/UI/AssemblyMenu.prefab");
        ConfigurePrefab("Assets/_GAME/Prefabs/UI/FlightMenu.prefab");
        AssetDatabase.SaveAssets();
        Debug.Log("Mission button hints configured: controller profiles, assembly/customization/flight steps and menu targets.");
    }

    public static void BuildProfiles()
    {
        const string folder = "Assets/_GAME/Art/ControllerHints/Models";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/_GAME/Art/ControllerHints", "Models");
        var catalog = Resources.Load<SparrowControllerCatalog>("ControllerModels");
        var paths = new[] {"PICO 4U L", "PICO 4U R", "PICO 4 L", "PICO 4 R", "Neo 3 L", "Neo 3 R"}
            .Select(n => "Packages/com.unity.xr.picoxr/Assets/Resources/Controller/" + n + ".prefab")
            .Concat(catalog.variants.SelectMany(v => new[] {AssetDatabase.GetAssetPath(v.left), AssetDatabase.GetAssetPath(v.right)}));
        var surfaces = new List<ControllerButtonHintProfiles.Surface>();
        var visited = new HashSet<(Mesh, string)>();
        foreach (var path in paths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) throw new InvalidOperationException("Missing controller: " + path);
            foreach (var skin in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach (var bone in skin.bones)
            {
                if (bone == null || bone.name == "Skin" || bone.name.EndsWith("Pico", StringComparison.Ordinal)
                    || !visited.Add((skin.sharedMesh, bone.name))) continue;
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(skin.sharedMesh, out string guid, out long localId);
                string output = folder + "/" + guid + "_" + localId + "_" + bone.name + ".asset";
                surfaces.Add(new ControllerButtonHintProfiles.Surface { Source = skin.sharedMesh, Bone = bone.name,
                    Mesh = ControllerButtonHintMeshBuilder.Build(prefab, bone.name, output) });
            }
        }
        const string profilePath = "Assets/_GAME/Resources/ControllerButtonHintProfiles.asset";
        var profiles = AssetDatabase.LoadAssetAtPath<ControllerButtonHintProfiles>(profilePath);
        if (profiles == null)
        {
            profiles = ScriptableObject.CreateInstance<ControllerButtonHintProfiles>();
            AssetDatabase.CreateAsset(profiles, profilePath);
        }
        profiles.Surfaces = surfaces.ToArray();
        EditorUtility.SetDirty(profiles);
    }

    private static void ConfigureMissions()
    {
        var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
        bool temporary = actions == null;
        if (temporary) actions = ScriptableObject.CreateInstance<InputActionAsset>();
        var map = actions.FindActionMap("MissionHints", false) ?? actions.AddActionMap("MissionHints");
        Add("Grab", "<XRController>{LeftHand}/grip", "<XRController>{RightHand}/grip");
        Add("Create", "<XRController>{LeftHand}/menuButton", "<XRController>{RightHand}/trigger",
            "<XRController>{LeftHand}/grip", "<XRController>{RightHand}/grip");
        Add("SelectBody", "<XRController>{LeftHand}/primaryButton", "<XRController>{RightHand}/trigger");
        Add("Detach", "<XRController>{LeftHand}/primaryButton", "<XRController>{LeftHand}/grip", "<XRController>{RightHand}/grip");
        Add("LeftStick", "<XRController>{LeftHand}/primary2DAxis");
        Add("RightStick", "<XRController>{RightHand}/primary2DAxis");
        System.IO.File.WriteAllText(InputPath, actions.ToJson());
        AssetDatabase.ImportAsset(InputPath, ImportAssetOptions.ForceSynchronousImport);
        if (temporary) UnityEngine.Object.DestroyImmediate(actions);
        actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
        var refs = new Dictionary<string, InputActionReference>();
        foreach (var a in actions)
        {
            string path = "Assets/_GAME/Art/ControllerHints/Mission_" + a.name + ".asset";
            var reference = AssetDatabase.LoadAssetAtPath<InputActionReference>(path);
            if (reference == null) { reference = InputActionReference.Create(a); AssetDatabase.CreateAsset(reference, path); }
            else { reference.Set(a); EditorUtility.SetDirty(reference); }
            refs.Add(a.name, reference);
        }
        foreach (var guid in AssetDatabase.FindAssets("t:MissionDefinition"))
        {
            var definition = AssetDatabase.LoadAssetAtPath<MissionDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (var step in definition.Steps)
            {
                if (step is AssemblyTutorialStepData assembly)
                {
                    if (assembly.Action == AssemblyTutorialStepData.Objective.InspectInstalledPart ||
                        assembly.Action == AssemblyTutorialStepData.Objective.DetachSelectedPart ||
                        assembly.Action == AssemblyTutorialStepData.Objective.ReinstallSelectedPart)
                    {
                        step.ControllerButtonAction = refs[assembly.Action == AssemblyTutorialStepData.Objective.InspectInstalledPart
                            ? "SelectBody" : assembly.Action == AssemblyTutorialStepData.Objective.DetachSelectedPart ? "Detach" : "Grab"];
                        step.MenuButtonHints = Array.Empty<string>();
                    }
                    else if (assembly.Action == AssemblyTutorialStepData.Objective.Validate)
                        step.MenuButtonHints = new[] { "Drone.Validate" };
                    else
                    {
                        step.ControllerButtonAction = assembly.Action == AssemblyTutorialStepData.Objective.CreateBottomPlate
                            ? definition.Steps.OfType<AssemblyTutorialStepData>()
                                .Single(s => s.Action == AssemblyTutorialStepData.Objective.Validate).ControllerButtonAction
                            : refs["Grab"];
                        step.MenuButtonHints = assembly.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate
                            ? Array.Empty<string>()
                            : new[] { "Category." + Category(assembly.PartType), "Part." + assembly.PartType };
                    }
                }
                else if (step is CustomizationTutorialStepData custom)
                {
                    step.MenuButtonHints = custom.Action switch
                    {
                        CustomizationTutorialStepData.Objective.CreateAndInstallBody => new[] {"Category.Body", "Part.Body"},
                        CustomizationTutorialStepData.Objective.Length => new[] {"Body.ToggleProperties", "Body.Whole", "Body.ScaleMode", "Body.ZMinus", "Body.ZPlus"},
                        CustomizationTutorialStepData.Objective.NoseWidth => new[] {"Body.ToggleProperties", "Body.Nose", "Body.ScaleMode", "Body.XMinus", "Body.XPlus"},
                        CustomizationTutorialStepData.Objective.Rotation => new[] {"Body.ToggleProperties", "Body.Whole", "Body.RotateMode", "Body.XMinus", "Body.XPlus", "Body.YMinus", "Body.YPlus", "Body.ZMinus", "Body.ZPlus"},
                        CustomizationTutorialStepData.Objective.Position => new[] {"Body.ToggleProperties", "Body.Whole", "Body.MoveMode", "Body.XMinus", "Body.XPlus", "Body.YMinus", "Body.YPlus", "Body.ZMinus", "Body.ZPlus"},
                        CustomizationTutorialStepData.Objective.OpenMaterial => new[] {"Body.ToggleProperties"},
                        CustomizationTutorialStepData.Objective.Material => new[] {"Part.Material", "Body.ToggleProperties", "Part.Appearance"},
                        CustomizationTutorialStepData.Objective.Color => new[] {"Part.Color", "Body.ToggleProperties", "Part.Appearance"},
                        CustomizationTutorialStepData.Objective.Smoothness => new[] {"Part.Smoothness", "Body.ToggleProperties", "Part.Appearance"},
                        CustomizationTutorialStepData.Objective.Metallic => new[] {"Part.Metallic", "Body.ToggleProperties", "Part.Appearance"},
                        _ => Array.Empty<string>()
                    };
                    if (custom.Action == CustomizationTutorialStepData.Objective.CreateAndInstallBody) step.ControllerButtonAction = refs["Create"];
                    if (custom.Action == CustomizationTutorialStepData.Objective.Length) step.ControllerButtonAction = refs["SelectBody"];
                }
                else if (step is FlightTutorialStepData flight)
                {
                    if (flight.Action >= FlightTutorialStepData.Objective.Altitude)
                        step.ControllerButtonAction = refs[flight.Action <= FlightTutorialStepData.Objective.YawRight ? "LeftStick" : "RightStick"];
                    if (step.name == "ControlModes") step.MenuButtonHints = new[] {"Flight.Settings", "Flight.Modes", "Flight.Mode"};
                }
                else if (step is LaunchFlightStepData) step.MenuButtonHints = new[] {"Drone.Launch", "Drone.ConfirmEnvironment"};
                else if (step is CreatePartStepData create)
                {
                    step.ControllerButtonAction ??= refs["Create"];
                    step.MenuButtonHints = new[] {"Category." + Category(create.RequiredPartType), "Part." + create.RequiredPartType};
                }
                else continue;
                EditorUtility.SetDirty(step);
            }
        }
        void Add(string name, params string[] paths)
        {
            if (map.FindAction(name, false) != null) return;
            var action = map.AddAction(name, InputActionType.Value);
            foreach (string path in paths) action.AddBinding(path);
        }
    }

    public static string Category(PartType type) => type switch
    {
        PartType.Body => "Body", PartType.Motor => "Motors", PartType.Propeller => "Propeller",
        PartType.BottomPlate or PartType.TopPlate or PartType.Arm or PartType.UnderPlate => "Frame",
        _ => "Other"
    };

    private static void ConfigureScene(string path, bool buildControllerBindings)
    {
        var scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        var active = SceneManager.GetActiveScene();
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            foreach (var root in scene.GetRootGameObjects()) ConfigureTargets(root);
            if (buildControllerBindings)
            {
                SceneManager.SetActiveScene(scene);
                ControllerButtonHintBindingsBuilder.BuildScene(scene);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void ConfigurePrefab(string path)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try { ConfigureTargets(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static void ConfigureTargets(GameObject root)
    {
        foreach (var menu in root.GetComponentsInChildren<AssemblyMenuView>(true))
        {
            var data = new SerializedObject(menu);
            var categories = data.FindProperty("categories");
            for (int i = 0; i < categories.arraySize; i++)
                if (categories.GetArrayElementAtIndex(i).objectReferenceValue is Button button) Tag(button, "Category." + button.name);
        }
        foreach (var body in root.GetComponentsInChildren<BodyCustomizationView>(true))
        {
            var controls = (GameObject)new SerializedObject(body).FindProperty("controls").objectReferenceValue;
            foreach (var button in controls.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentTarget(i) == body)
                    Tag(button, "Body." + button.onClick.GetPersistentMethodName(i));
        }
        foreach (var panel in root.GetComponentsInChildren<PartPanelUI>(true))
        {
            var so = new SerializedObject(panel);
            foreach (var pair in new[] {("_materialDropdown", "Part.Material"), ("colorButton", "Part.Color"),
                ("_smoothnessSlider", "Part.Smoothness"), ("_metalnessSlider", "Part.Metallic")})
                if (so.FindProperty(pair.Item1).objectReferenceValue is Selectable selectable) Tag(selectable, pair.Item2);
        }
        foreach (var button in root.GetComponentsInChildren<Button>(true))
        {
            string id = button.name switch { "ValidateButton" => "Drone.Validate", "LaunchFlight" => "Drone.Launch",
                "DetailsToggle" => "Part.Appearance", _ => null };
            if (button.name == "Confirm" && button.transform.parent.name == "EnvironmentSelection") id = "Drone.ConfirmEnvironment";
            if (id != null) Tag(button, id);
        }
        foreach (var menu in root.GetComponentsInChildren<FlightMenuView>(true))
        {
            var so = new SerializedObject(menu);
            Tag((Selectable)so.FindProperty("settingsButton").objectReferenceValue, "Flight.Settings");
            Tag((Selectable)so.FindProperty("modesButton").objectReferenceValue, "Flight.Modes");
            var buttons = so.FindProperty("modeButtons");
            for (int i = 0; i < buttons.arraySize; i++) Tag((Selectable)buttons.GetArrayElementAtIndex(i).objectReferenceValue, "Flight.Mode");
        }
    }

    private static void Tag(Component target, string id)
    {
        if (target == null) return;
        var view = target.GetComponent<MenuButtonHintView>() ?? Undo.AddComponent<MenuButtonHintView>(target.gameObject);
        var data = new SerializedObject(view);
        data.FindProperty("targetId").stringValue = id;
        data.ApplyModifiedProperties();
        EditorUtility.SetDirty(view);
    }
}
#endif
