#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.UI;

public static class TutorialStepControlsSetup
{
    [MenuItem("Tools/BAS VR/Configure Tutorial Step Controls")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        const string path = "Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var view = root.GetComponent<TutorialMissionPanel>();
            var so = new SerializedObject(view);
            // World-space panels share the default order so the closer UI receives the ray.
            var panel = (RectTransform)so.FindProperty("panel").objectReferenceValue;
            panel.GetComponent<Canvas>().sortingOrder = 0;
            var actions = (RectTransform)so.FindProperty("completionActions").objectReferenceValue;
            var finish = actions.Find("Finish").GetComponent<Button>();
            var nextTransform = actions.Find("Next");
            var next = nextTransform != null ? nextTransform.GetComponent<Button>() :
                UnityEngine.Object.Instantiate(actions.Find("Repeat").gameObject, actions).GetComponent<Button>();
            next.name = "Next";
            next.onClick = new Button.ButtonClickedEvent();
            UnityEventTools.AddPersistentListener(next.onClick, view.NextStep);
            next.GetComponent<RectTransform>().anchoredPosition = new Vector2(285, 0);
            LocalizedGameText.Set(next.GetComponentInChildren<TMP_Text>(true), "Следующий шаг");
            next.gameObject.SetActive(true);

            // A click must never finish training. Only the hold component can do so.
            finish.onClick = new Button.ButtonClickedEvent();
            LocalizedGameText.Set(finish.GetComponentInChildren<TMP_Text>(true), "Завершить · удерживай 1,5 с");
            var label = finish.GetComponentInChildren<TMP_Text>(true).rectTransform;
            label.anchoredPosition = new Vector2(-23, 0);
            label.sizeDelta = new Vector2(466, 72);
            var hold = finish.GetComponent<TutorialFinishHoldButton>() ?? finish.gameObject.AddComponent<TutorialFinishHoldButton>();
            var ring = finish.transform.Find("Hold progress") as RectTransform;
            if (ring == null)
            {
                ring = new GameObject("Hold progress", typeof(RectTransform)).GetComponent<RectTransform>();
                ring.SetParent(finish.transform, false);
            }
            ring.gameObject.layer = finish.gameObject.layer;
            ring.anchorMin = ring.anchorMax = new Vector2(1f, .5f);
            ring.pivot = new Vector2(.5f, .5f);
            ring.anchoredPosition = new Vector2(-35, 0);
            ring.sizeDelta = new Vector2(48, 48);
            var graphic = ring.GetComponent<TutorialHoldProgress>() ?? ring.gameObject.AddComponent<TutorialHoldProgress>();
            graphic.color = AmberUiTheme.Gold;
            graphic.raycastTarget = false;
            if (!ring.TryGetComponent<CurvedPanelMeshEffect>(out _)) ring.gameObject.AddComponent<CurvedPanelMeshEffect>();
            var holdSo = new SerializedObject(hold);
            holdSo.FindProperty("owner").objectReferenceValue = view;
            holdSo.FindProperty("button").objectReferenceValue = finish;
            holdSo.FindProperty("progress").objectReferenceValue = graphic;
            holdSo.ApplyModifiedPropertiesWithoutUndo();
            so.FindProperty("nextAction").objectReferenceValue = next.transform;
            so.FindProperty("finishHold").objectReferenceValue = hold;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>("Assets/_GAME/0_Scripts/MissionsSystem/Definitions/AssTutorMission.asset");
        var steps = mission.Steps.OfType<AssemblyTutorialStepData>();
        var rows = LocalizationSetup.ReadTranslations();
        var grab = steps.Single(s => s.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate);
        var arms = steps.Single(s => s.Action == AssemblyTutorialStepData.Objective.Install && s.PartType == PartType.Arm);
        Undo.RecordObjects(new UnityEngine.Object[] { grab, arms }, "Move installation preview explanation");
        grab.Description = rows.Single(r => r[0] == "text.9922ec60df005642")[1];
        arms.Description = rows.Single(r => r[0] == "text.d1f7379acc6d983b")[1];
        EditorUtility.SetDirty(grab); EditorUtility.SetDirty(arms);

        var collection = LocalizationEditorSettings.GetStringTableCollection(BasLocalization.TableName);
        var codes = new[] { "ru", "en", "zh-Hans" };
        foreach (var key in new[] { "text.9922ec60df005642", "text.d1f7379acc6d983b", "tutorial.nextStep", "tutorial.finishHold" })
        {
            var row = rows.Single(r => r[0] == key);
            for (int i = 0; i < codes.Length; i++)
            {
                var table = (StringTable)collection.GetTable(new LocaleIdentifier(codes[i]));
                table.AddEntry(key, row[i + 1]);
                EditorUtility.SetDirty(table);
            }
        }
        EditorUtility.SetDirty(collection.SharedData);
        AssetDatabase.SaveAssets();
        Debug.Log("Tutorial next-step and hold-to-finish controls configured.");
    }
}
#endif
