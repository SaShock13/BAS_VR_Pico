#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public static class AssemblyDisassemblyTutorialVerification
{
    [MenuItem("Tools/BAS VR/Verify Appearance and Disassembly Tutorial")]
    public static void Run()
    {
        Require(!Application.isPlaying, "Edit Mode only.");
        var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>(
            "Assets/_GAME/0_Scripts/MissionsSystem/Definitions/AssTutorMission.asset");
        Require(mission.Steps.Count == 16, "Expected assembly, disassembly, failed validation, repair and successful validation.");
        Require(((AssemblyTutorialStepData)mission.Steps[13]).Action == AssemblyTutorialStepData.Objective.ValidateMissingPropeller &&
                ((AssemblyTutorialStepData)mission.Steps[14]).Action == AssemblyTutorialStepData.Objective.ReinstallSelectedPart,
            "Failed validation must precede repair.");
        Require(((AssemblyTutorialStepData)mission.Steps[0]).Action == AssemblyTutorialStepData.Objective.CreateBottomPlate &&
                ((AssemblyTutorialStepData)mission.Steps[1]).Action == AssemblyTutorialStepData.Objective.GrabBottomPlate,
            "Creation must precede the dedicated grabbing step.");
        foreach (var install in mission.Steps.OfType<AssemblyTutorialStepData>().Where(s =>
                     s.Action == AssemblyTutorialStepData.Objective.Install && s.PartType != PartType.Arm))
            Require(!install.WithControllerNames(install.Description).Contains("Grip") &&
                    !install.WithControllerNames(install.Description).Contains("Trigger"),
                "Repeated basic controls in " + install.name);
        Require(((AssemblyTutorialStepData)mission.Steps.Last()).Action == AssemblyTutorialStepData.Objective.Validate,
            "Validation must follow reassembly.");
        foreach (var guid in AssetDatabase.FindAssets("t:MaterialDefinition"))
        {
            var definition = AssetDatabase.LoadAssetAtPath<MaterialDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(definition.MaterialReference.AssetGUID));
            Require(material != null && material.shader.name == "BAS VR/Part Appearance Lit", "Material not migrated: " + definition.Id);
            for (int pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
            Require(!ShaderUtil.ShaderHasError(material.shader), "Shader failed: " + definition.Id);
        }

        using var bus = new EventBus(new Logger(), new DiContainer());
        bus.Initialize();
        var scene = EditorSceneManager.NewPreviewScene();
        var data = new List<AssemblyTutorialStepData>();
        var active = new List<MissionStep>();
        try
        {
            VerifyPresets(scene, bus);
            var go = new GameObject("Tutorial verification");
            SceneManager.MoveGameObjectToScene(go, scene);
            var binder = go.AddComponent<SceneMissionBinder>();
            binder.EventBus = bus;
            binder.Selection = new SelectionService();
            binder._hintScenario = new Hints();
            binder._AssemblySystem = new Clean_AssemblySystem(bus, new Logger(), null, null, null, new DiContainer(), null, null, null, null);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var parts = (Dictionary<string, PartDomainState>)typeof(Clean_AssemblySystem).GetField("_parts", hidden).GetValue(binder._AssemblySystem);
            var drones = (Dictionary<string, DroneDomainState>)typeof(Clean_AssemblySystem).GetField("_drones", hidden).GetValue(binder._AssemblySystem);
            parts.Add("created-base", new PartDomainState("created-base", "base", PartType.BottomPlate, default));
            parts.Add("other-base", new PartDomainState("other-base", "base", PartType.BottomPlate, default));
            parts.Add("wrong-created", new PartDomainState("wrong-created", "motor", PartType.Motor, default));
            var introduction = new MissionContext { Definition = mission, TutorialDroneId = "stale" };
            var create = mission.Steps[0].CreateStep(binder);
            create.Initialize(introduction); create.Enter(); active.Add(create);
            bus.Publish(new PartGrabStartedEvent { InstanceId = "created-base" });
            bus.Publish(new Clean_PartCreatedEvent { InstanceId = "wrong-created" });
            Require(!create.IsCompleted && introduction.TutorialDroneId == null, "Creation accepted grabbing or wrong part type.");
            bus.Publish(new Clean_PartCreatedEvent { InstanceId = "created-base" });
            Require(create.IsCompleted && introduction.TutorialDroneId == "created-base", "First creation was not tracked.");
            create.Exit(); active.Remove(create);
            var grab = mission.Steps[1].CreateStep(binder);
            grab.Initialize(introduction); grab.Enter(); active.Add(grab);
            Require(!grab.IsCompleted, "Grabbing completed before a grab.");
            bus.Publish(new Clean_PartCreatedEvent { InstanceId = "other-base" });
            bus.Publish(new PartGrabStartedEvent { InstanceId = "other-base" });
            Require(!grab.IsCompleted && introduction.TutorialDroneId == "created-base", "Wrong lower plate accepted.");
            bus.Publish(new PartGrabStartedEvent { InstanceId = "created-base" });
            Require(grab.IsCompleted, "Created lower plate cannot complete grabbing step.");
            grab.Exit(); active.Remove(grab);
            var drone = new DroneDomainState("root"); drones.Add("root", drone);
            var otherDrone = new DroneDomainState("other"); drones.Add("other", otherDrone);
            PartDomainState Part(string id, PartType type, DroneDomainState owner)
            {
                var part = new PartDomainState(id, id, type, default) { DroneId = owner.InstanceId };
                part.AttachToPartSocket("motor", "socket"); parts.Add(id, part); owner.partInstanseIds.Add(id); return part;
            }
            var propeller = Part("prop", PartType.Propeller, drone);
            Part("motor", PartType.Motor, drone);
            Part("foreign", PartType.Propeller, otherDrone);
            Part("replacement", PartType.Propeller, drone);
            var context = new MissionContext { Definition = mission, TutorialDroneId = "root" };
            MissionStep Step(AssemblyTutorialStepData.Objective action)
            {
                var d = ScriptableObject.CreateInstance<AssemblyTutorialStepData>(); data.Add(d);
                d.Action = action; d.PartType = PartType.Propeller;
                var step = d.CreateStep(binder); step.Initialize(context); step.Enter(); active.Add(step); return step;
            }
            void Exit(MissionStep step) { step.Exit(); active.Remove(step); }
            void Select(string id) => binder.Selection.Select(new SelectionTarget(SelectionType.Part, id));

            var inspect = Step(AssemblyTutorialStepData.Objective.InspectInstalledPart);
            Select("foreign"); Require(!inspect.IsCompleted, "Other drone accepted.");
            Select("motor"); Require(!inspect.IsCompleted, "Wrong part type accepted.");
            Select("prop"); Require(inspect.IsCompleted && context.TutorialDisassemblyPartId == "prop", "Selection not remembered.");
            Exit(inspect);
            Select("replacement"); Require(context.TutorialDisassemblyPartId == "prop", "Selection subscription leaked after exit.");

            var detach = Step(AssemblyTutorialStepData.Objective.DetachSelectedPart);
            bus.Publish(new PartSocketDetachRequest { PartInstanceId = "prop" });
            detach.Tick(); Require(!detach.IsCompleted, "Request completed without actual detachment.");
            propeller.Detach(); propeller.DroneId = null; drone.partInstanseIds.Remove("prop");
            bus.Publish(new PartSocketDetachRequest { PartInstanceId = "replacement" });
            detach.Tick(); Require(!detach.IsCompleted, "Wrong detach completed the step.");
            bus.Publish(new PartSocketDetachRequest { PartInstanceId = "prop" });
            detach.Tick(); Require(detach.IsCompleted, "Actual detachment not detected."); Exit(detach);

            var failedValidation = Step(AssemblyTutorialStepData.Objective.ValidateMissingPropeller);
            data[data.Count - 1].RequiredCount = 4;
            bus.Publish(new ManualDroneValidationFailedEvent("other"));
            Require(!failedValidation.IsCompleted, "Another drone's failed validation accepted.");
            bus.Publish(new ManualDroneValidationPassedEvent("root"));
            Require(!failedValidation.IsCompleted, "Successful validation accepted as the missing-propeller lesson.");
            bus.Publish(new ManualDroneValidationFailedEvent("root"));
            Require(failedValidation.IsCompleted, "Failed validation with a missing propeller not detected.");
            Exit(failedValidation);

            var reinstall = Step(AssemblyTutorialStepData.Objective.ReinstallSelectedPart);
            reinstall.Tick(); Require(!reinstall.IsCompleted, "Free part accepted as installed.");
            propeller.AttachToPartSocket("wrong-motor", "socket"); propeller.DroneId = "root"; drone.partInstanseIds.Add("prop");
            bus.Publish(new DronesRebuiltEvent()); reinstall.Tick(); Require(!reinstall.IsCompleted, "Wrong motor accepted.");
            propeller.AttachToPartSocket("motor", "wrong-socket");
            bus.Publish(new DronesRebuiltEvent()); reinstall.Tick(); Require(!reinstall.IsCompleted, "Wrong socket accepted.");
            propeller.AttachToPartSocket("motor", "socket");
            bus.Publish(new DronesRebuiltEvent()); reinstall.Tick(); Require(reinstall.IsCompleted, "Original attachment not accepted."); Exit(reinstall);
            Debug.Log("PASS: four appearance shaders/all passes; preset/slider MPB values on every mesh; tutorial order; wrong drone/type; selection disposal; actual detach; same-part/same-motor/same-socket reassembly.");
        }
        finally
        {
            foreach (var step in active) step.Exit();
            foreach (var d in data) UnityEngine.Object.DestroyImmediate(d);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void VerifyPresets(Scene scene, IEventBus bus)
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var config = AssetDatabase.FindAssets("t:PartConfig")
            .Select(g => AssetDatabase.LoadAssetAtPath<PartConfig>(AssetDatabase.GUIDToAssetPath(g)))
            .First(c => c.Prefab != null && !c.HasConstantMaterial && c.name == "D6BodyConfig");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(config.Prefab, scene);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var view = go.GetComponent<DronePartView>();
        if (view == null) view = go.AddComponent<DronePartView>();
        view.Init("appearance-verification", bus, false);
        var renderers = (Renderer[])typeof(DronePartView).GetField("_renderers", hidden).GetValue(view);
        var presets = new VisualPresetRepository();
        foreach (var guid in AssetDatabase.FindAssets("t:MaterialDefinition"))
        {
            var definition = AssetDatabase.LoadAssetAtPath<MaterialDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(definition.MaterialReference.AssetGUID));
            // Simulate an already loaded shared material, avoiding Addressables initialization in Edit Mode.
            foreach (var renderer in renderers)
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();
            typeof(DronePartView).GetField("_appearanceMaterial", hidden).SetValue(view, material);
            typeof(DronePartView).GetField("_appearanceMaterialId", hidden).SetValue(view, definition.Id);
            var visual = new PartVisualProperties { MaterialId = definition.Id, Color = Color.cyan, Metallic = .3f, Smoothness = .6f };
            presets.Save(new VisualPreset { Id = definition.Id, Visual = visual });
            view.ApplyVisualPreview(visual).GetAwaiter().GetResult();
            view.ApplyPreviewMetallness(.9f);
            Check(.9f);
            view.ApplyVisualCommitted(presets.Get(definition.Id).Visual);
            Check(.3f);
            void Check(float metallic)
            {
                foreach (var renderer in renderers)
                {
                    var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block);
                    Require(Mathf.Approximately(block.GetFloat(ShaderIds.Metallic), metallic) &&
                        Mathf.Approximately(block.GetFloat(ShaderIds.Smoothness), .6f), "Preset/slider did not reach mesh: " + definition.Id);
                }
            }
        }
        UnityEngine.Object.DestroyImmediate(go);
    }

    private static void Require(bool valid, string message) { if (!valid) throw new InvalidOperationException(message); }
    private sealed class Hints : IHintScenarioController
    {
        public void StartScenario(HintContext context) { }
        public void StopScenario() { }
    }
    private sealed class Logger : IAppLogger
    {
        public bool IsDebugEnabled => false;
        public void Initialize() { }
        public void Log(string message) { }
        public void LogWarning(string message) { }
        public void LogError(string message) => throw new InvalidOperationException(message);
    }
}
#endif
