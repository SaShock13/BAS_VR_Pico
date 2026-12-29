#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class AssemblyTutorialTextSetup
{
    [MenuItem("Tools/BAS VR/Update Assembly Tutorial Texts")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Edit Mode only.");
        const string path = "Assets/_GAME/0_Scripts/MissionsSystem/Definitions/AssTutorMission.asset";
        var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>(path);
        var steps = mission.Steps.OfType<AssemblyTutorialStepData>().ToList();
        var validate = steps.Single(s => s.Action == AssemblyTutorialStepData.Objective.Validate);
        var reinstall = steps.Single(s => s.Action == AssemblyTutorialStepData.Objective.ReinstallSelectedPart);
        var failed = steps.SingleOrDefault(s => s.Action == AssemblyTutorialStepData.Objective.ValidateMissingPropeller);
        if (failed == null)
        {
            failed = ScriptableObject.CreateInstance<AssemblyTutorialStepData>();
            failed.name = "ValidateMissingPropeller";
            failed.Action = AssemblyTutorialStepData.Objective.ValidateMissingPropeller;
            AssetDatabase.AddObjectToAsset(failed, path);
        }
        Undo.RecordObjects(steps.Cast<UnityEngine.Object>().Append(mission).Append(failed).ToArray(), "Update assembly training");
        Set(AssemblyTutorialStepData.Objective.CreateBottomPlate,
            "Начнём с создания детали. Открой меню деталей кнопкой Menu на левом контроллере и выбери категорию «Рама». Детали в категории можно листать стрелками. Наведи правый луч на нижнюю пластину и нажми правый Trigger — триггер под указательным пальцем. Деталь появится перед тобой. Так создаются и остальные детали.");
        Set(AssemblyTutorialStepData.Objective.GrabBottomPlate,
            "Возьми созданную нижнюю пластину: поднеси к ней контроллер и зажми Grip — боковую кнопку захвата. Держи Grip, чтобы удерживать деталь, и отпусти, чтобы положить её.");
        Install(PartType.Arm, "Теперь добавим лучи рамы. Обычно их четыре или больше. Ты уже умеешь создавать детали: выбери категорию «Рама», создай четыре луча и установи их на нашу нижнюю пластину. Поднеси луч к подходящему креплению. Если его можно установить, появится превью — изображение детали на месте крепления. Отпусти Grip, чтобы закрепить луч.");
        Install(PartType.Motor, "Тягу дрона создают пропеллеры, а вращают их моторы. Создай моторы и установи по одному на каждый луч.");
        Install(PartType.Propeller, "Теперь пришло время пропеллеров. Закрепи на каждом моторе по одному пропеллеру. Выбирай размер так, чтобы пропеллеры не пересекались друг с другом и с другими деталями дрона.");
        Install(PartType.FlyController, "Теперь установим мозг нашего дрона — полётный контроллер. Это небольшая плата, которая размещается в стеке электроники примерно посередине нижней пластины. В категории «Электроника» есть несколько вариантов: выбери один и установи на дрон.");
        Install(PartType.Esc, "Оборотами моторов управляет регулятор оборотов — ESC. Регулятор 4 в 1 управляет сразу четырьмя моторами и удобен для квадрокоптера. Одноканальные ESC управляют одним мотором: их ставят по одному на каждый мотор, обычно на лучах. Это удобно, если моторов больше четырёх. У нас четыре мотора: создай в категории «Электроника» ESC 4 в 1 и установи в стек электроники над полётным контроллером.");
        Install(PartType.RadioReceiver, "Оператор управляет дроном с пульта. Чтобы получать команды с пульта, дрону нужен радиоприёмник. Выбери его в категории «Электроника» и установи на свободное крепление на нижней пластине.");
        Install(PartType.RadioAntenna, "Радиоприёмнику нужна антенна. Её удобно разместить на верхней пластине. Создай верхнюю пластину из категории «Рама» и антенну из категории «Электроника». Установи антенну на верхнюю пластину, пока сама пластина ещё не закреплена на дроне.");
        Install(PartType.TopPlate, "Теперь установи верхнюю пластину с антенной на раму над нижней пластиной.");
        Install(PartType.Battery, "Для питания моторов и электроники нужен аккумулятор. Выбери батарею в категории «Электроника» и установи на подходящее крепление. Обычно аккумулятор размещают сверху на верхней пластине или снизу под нижней.");
        Set(AssemblyTutorialStepData.Objective.DetachSelectedPart,
            "Продолжай удерживать X на левом контроллере и захвати выбранный пропеллер кнопкой Grip. Он отсоединится от мотора. Пока держишь сам дрон, захват отдельных деталей заблокирован. Положи пропеллер рядом и отпусти X. Пока оставим дрон без одного пропеллера.");
        failed.PartType = PartType.Propeller;
        failed.RequiredCount = 4;
        failed.ControllerButtonAction = validate.ControllerButtonAction;
        failed.MenuButtonHints = validate.MenuButtonHints;
        failed.CompletionMessage = string.Empty;
        failed.PlayCompletionSound = false;
        failed.Description = "Проверим, заметит ли валидация недостающую деталь. Наведи луч на нижнюю пластину дрона и нажми правый Trigger. На панели дрона выбери «Валидация» тем же Trigger. Пройди проверку и посмотри на ошибку: на одном из моторов нет пропеллера.";
        reinstall.Description = "Валидация не пройдена: на одном из моторов отсутствует пропеллер. Возьми снятый пропеллер и установи обратно на тот же мотор. Дождись появления превью и отпусти Grip.";
        validate.Description = "Теперь пройди валидацию заново: выбери дрон и нажми «Валидация» на его панели. Если остались ошибки, исправь их и повтори проверку. Для завершения обучения дрон должен успешно пройти валидацию.";
        steps.Remove(failed);
        steps.Remove(reinstall);
        steps.Insert(steps.IndexOf(validate), failed);
        steps.Insert(steps.IndexOf(validate), reinstall);
        mission.Steps = steps.Cast<MissionStepData>().ToList();
        mission.Briefing = "Соберём учебный дрон, познакомимся с выбором и отсоединением деталей, найдём ошибку при валидации и исправим её. Y слева — отменить действие, B справа — повторить.";
        mission.CompletionMessage = "Дрон собран и успешно прошёл валидацию — теперь он готов к полёту! Можешь отправиться летать или перейти к обучению кастомизации и создать свой дизайн. Готовый и проверенный дрон можно сохранить в ангар: выбери дрон и нажми «Отправить дрон в ангар» на его панели. В ангаре помещается до пяти дронов.";
        foreach (var step in steps) EditorUtility.SetDirty(step);
        EditorUtility.SetDirty(mission);
        AssetDatabase.SaveAssets();
        Debug.Log("Assembly tutorial updated: " + mission.Steps.Count + " steps.");

        void Set(AssemblyTutorialStepData.Objective action, string text) =>
            steps.Single(s => s.Action == action).Description = text;
        void Install(PartType type, string text) =>
            steps.Single(s => s.Action == AssemblyTutorialStepData.Objective.Install && s.PartType == type).Description = text;
    }
}
#endif
