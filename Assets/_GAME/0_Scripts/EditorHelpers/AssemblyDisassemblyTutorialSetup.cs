#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static class AssemblyDisassemblyTutorialSetup
{
    private const string MissionPath = "Assets/_GAME/0_Scripts/MissionsSystem/Definitions/AssTutorMission.asset";
    private const string HintsPath = "Assets/_GAME/Art/ControllerHints/MissionHintActions.inputactions";

    [MenuItem("Tools/BAS VR/Configure Appearance and Disassembly Tutorial")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Configure assets outside Play Mode.");
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_GAME/Materials/PartMaterials/PartAppearanceLit.shader");
        if (shader == null || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("Part appearance shader is missing or has errors.");
        foreach (var guid in AssetDatabase.FindAssets("t:MaterialDefinition"))
        {
            var definition = AssetDatabase.LoadAssetAtPath<MaterialDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(definition.MaterialReference.AssetGUID));
            if (material == null) throw new InvalidOperationException("Missing material: " + definition.Id);
            if (material.shader == shader) continue;
            if (material.shader.name != "Universal Render Pipeline/Lit")
                throw new InvalidOperationException("Unsupported appearance shader: " + material.name);
            Undo.RecordObject(material, "Enable editable metallic");
            bool motionVectors = material.GetShaderPassEnabled("MotionVectors");
            bool xrMotionVectors = material.GetShaderPassEnabled("XRMotionVectors");
            material.shader = shader;
            material.SetShaderPassEnabled("MotionVectors", motionVectors);
            material.SetShaderPassEnabled("XRMotionVectors", xrMotionVectors);
            EditorUtility.SetDirty(material);
        }

        var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(HintsPath);
        var map = actions.FindActionMap("MissionHints", true);
        var detach = map.FindAction("Detach", false);
        if (detach == null)
        {
            detach = map.AddAction("Detach", InputActionType.Button);
            detach.AddBinding("<XRController>{LeftHand}/primaryButton");
            detach.AddBinding("<XRController>{LeftHand}/grip");
            detach.AddBinding("<XRController>{RightHand}/grip");
            System.IO.File.WriteAllText(HintsPath, actions.ToJson());
            AssetDatabase.ImportAsset(HintsPath, ImportAssetOptions.ForceSynchronousImport);
            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(HintsPath);
            detach = actions.FindAction("MissionHints/Detach", true);
        }
        const string detachHintPath = "Assets/_GAME/Art/ControllerHints/Mission_Detach.asset";
        var detachHint = AssetDatabase.LoadAssetAtPath<InputActionReference>(detachHintPath);
        if (detachHint == null)
        {
            detachHint = InputActionReference.Create(detach);
            AssetDatabase.CreateAsset(detachHint, detachHintPath);
        }
        else { detachHint.Set(detach); EditorUtility.SetDirty(detachHint); }

        var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>(MissionPath);
        var steps = mission.Steps.ToList();
        var validate = steps.OfType<AssemblyTutorialStepData>().Single(s => s.Action == AssemblyTutorialStepData.Objective.Validate);
        steps.Remove(validate);
        Add("InspectPropeller", AssemblyTutorialStepData.Objective.InspectInstalledPart,
            "Дрон собран! Теперь научимся работать с отдельной деталью. Поставь дрон на стол и отпусти Grip. Удерживай X (Primary) на левом контроллере. Наведи правый луч на любой пропеллер и нажми правый Trigger: его свойства появятся в панели детали. Выбор через Trigger не снимает деталь.",
            AssetDatabase.LoadAssetAtPath<InputActionReference>("Assets/_GAME/Art/ControllerHints/Mission_SelectBody.asset"),
            "Выбрана отдельная деталь. Теперь попробуем снять её.");
        Add("DetachPropeller", AssemblyTutorialStepData.Objective.DetachSelectedPart,
            "Сними только что выбранный пропеллер. Продолжай удерживать X слева и захвати этот пропеллер кнопкой Grip (боковая кнопка). Он отсоединится от мотора. Держи дрон на столе: если держать сам дрон, захват отдельных деталей заблокирован.",
            detachHint, "Пропеллер отсоединён. Вернём его на место.");
        Add("ReinstallPropeller", AssemblyTutorialStepData.Objective.ReinstallSelectedPart,
            "Отпусти X — режим отдельных деталей выключится. Удерживая снятый пропеллер кнопкой Grip, поднеси его к тому же мотору и отпусти Grip у крепления. Нужно вернуть именно снятый пропеллер на прежнее место.",
            AssetDatabase.LoadAssetAtPath<InputActionReference>("Assets/_GAME/Art/ControllerHints/Mission_Grab.asset"),
            "Пропеллер снова на месте. Осталось проверить дрон.");
        steps.Add(validate);
        Undo.RecordObject(mission, "Add disassembly tutorial");
        mission.Steps = steps;
        mission.Briefing = mission.Briefing.Replace("Собери учебный дрон и пройди валидацию.",
            "Собери учебный дрон, познакомься с выбором и отсоединением деталей и пройди валидацию.");
        mission.CompletionMessage = "Дрон собран и проверен! Ты умеешь выбирать отдельные детали, снимать их и устанавливать обратно.";
        EditorUtility.SetDirty(mission);
        AssemblyTutorialInteractionSetup.Run();
        AssetDatabase.SaveAssets();
        Debug.Log("Appearance materials and assembly disassembly tutorial configured.");

        void Add(string name, AssemblyTutorialStepData.Objective objective, string description,
            InputActionReference hint, string completion)
        {
            var step = steps.OfType<AssemblyTutorialStepData>().FirstOrDefault(s => s.Action == objective);
            if (step == null)
            {
                step = ScriptableObject.CreateInstance<AssemblyTutorialStepData>();
                step.name = name;
                AssetDatabase.AddObjectToAsset(step, MissionPath);
                steps.Add(step);
            }
            Undo.RecordObject(step, "Configure disassembly step");
            step.Action = objective;
            step.PartType = PartType.Propeller;
            step.RequiredCount = 1;
            step.Description = description;
            step.ControllerButtonAction = hint;
            step.MenuButtonHints = Array.Empty<string>();
            step.ObjectiveNotificationDuration = 20;
            step.CompletionMessage = completion;
            step.PlayCompletionSound = true;
            step.CompletionNotificationDuration = 3;
            EditorUtility.SetDirty(step);
        }
    }
}
#endif
