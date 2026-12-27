#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static class AssemblyTutorialInteractionSetup
{
    [MenuItem("Tools/BAS VR/Configure Assembly Tutorial Introduction")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Configure assets outside Play Mode.");
        const string path = "Assets/_GAME/0_Scripts/MissionsSystem/Definitions/AssTutorMission.asset";
        var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>(path);
        var steps = mission.Steps.ToList();
        var grab = steps.OfType<AssemblyTutorialStepData>().Single(s => s.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate);
        var create = steps.OfType<AssemblyTutorialStepData>().SingleOrDefault(s => s.Action == AssemblyTutorialStepData.Objective.CreateBottomPlate);
        if (create == null)
        {
            create = ScriptableObject.CreateInstance<AssemblyTutorialStepData>();
            create.name = "CreateBottomPlate";
            AssetDatabase.AddObjectToAsset(create, path);
        }
        steps.Remove(create);
        steps.Insert(steps.IndexOf(grab), create);
        Undo.RecordObject(create, "Explain part creation once");
        create.Action = AssemblyTutorialStepData.Objective.CreateBottomPlate;
        create.PartType = PartType.BottomPlate;
        create.Description = "Начнём с создания детали. Открой меню деталей кнопкой Menu на левом контроллере. Наведи правый луч на нижнюю пластину в разделе рамы и нажми правый Trigger — триггер под указательным пальцем. Деталь появится перед тобой. Так создаются и остальные детали.";
        create.ControllerButtonAction = steps.OfType<AssemblyTutorialStepData>()
            .Single(s => s.Action == AssemblyTutorialStepData.Objective.Validate).ControllerButtonAction;
        create.MenuButtonHints = new[] { "Category.Frame", "Part.BottomPlate" };
        create.ObjectiveNotificationDuration = 20;
        create.CompletionMessage = "Первая деталь создана! Теперь научимся брать её в руку.";
        create.PlayCompletionSound = true;
        create.CompletionNotificationDuration = 3;
        EditorUtility.SetDirty(create);

        Undo.RecordObject(grab, "Explain grabbing once");
        grab.Description = "Возьми созданную нижнюю пластину: поднеси к ней контроллер и зажми Grip — боковую кнопку захвата. Держи Grip, чтобы удерживать деталь, и отпусти, чтобы положить её. Для установки детали поднеси её к подходящему креплению и отпусти Grip.";
        grab.ControllerButtonAction = AssetDatabase.LoadAssetAtPath<InputActionReference>("Assets/_GAME/Art/ControllerHints/Mission_Grab.asset");
        grab.MenuButtonHints = Array.Empty<string>();
        EditorUtility.SetDirty(grab);

        foreach (var install in steps.OfType<AssemblyTutorialStepData>().Where(s => s.Action == AssemblyTutorialStepData.Objective.Install))
        {
            Undo.RecordObject(install, "Remove repeated grab instructions");
            int suffix = install.Description.IndexOf(" Захвати деталь кнопкой Grip", StringComparison.Ordinal);
            if (suffix >= 0) install.Description = install.Description.Substring(0, suffix);
            EditorUtility.SetDirty(install);
        }
        Update(AssemblyTutorialStepData.Objective.InspectInstalledPart,
            "Дрон собран! Теперь научимся выбирать отдельную деталь. Поставь дрон на стол. Удерживай X (Primary) на левом контроллере, наведи правый луч на любой пропеллер и нажми правый Trigger. Его свойства появятся в панели детали; сам пропеллер останется на дроне.");
        Update(AssemblyTutorialStepData.Objective.DetachSelectedPart,
            "Продолжай удерживать X на левом контроллере и захвати выбранный пропеллер кнопкой Grip. Он отсоединится от мотора. Дрон должен оставаться на столе: пока держишь сам дрон, захват отдельных деталей заблокирован.");
        Update(AssemblyTutorialStepData.Objective.ReinstallSelectedPart,
            "Отпусти X — режим отдельных деталей выключится. Верни снятый пропеллер на тот же мотор. Нужно установить именно снятую деталь на её прежнее место.");

        Undo.RecordObject(mission, "Separate creation and grabbing steps");
        mission.Steps = steps;
        mission.Briefing = "Соберём учебный дрон, познакомимся с выбором и отсоединением деталей и проверим готовность к полёту. Y слева — отменить действие, B справа — повторить.";
        EditorUtility.SetDirty(mission);
        AssetDatabase.SaveAssets();

        void Update(AssemblyTutorialStepData.Objective action, string description)
        {
            var step = steps.OfType<AssemblyTutorialStepData>().Single(s => s.Action == action);
            Undo.RecordObject(step, "Simplify assembly instructions");
            step.Description = description;
            EditorUtility.SetDirty(step);
        }
    }
}
#endif
