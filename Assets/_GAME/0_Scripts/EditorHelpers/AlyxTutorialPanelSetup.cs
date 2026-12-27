#if UNITY_EDITOR
using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class AlyxTutorialPanelSetup
{
    [MenuItem("Tools/BAS VR/UI/Style tutorial and fix material dropdowns")]
    public static void Run()
    {
        Edit("Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab", root =>
        {
            var canvas = root.GetComponentInChildren<Canvas>(true);
            if (canvas.TryGetComponent<Image>(out var image)) UnityEngine.Object.DestroyImmediate(image);
            var shell = canvas.GetComponent<AlyxPanelGraphic>() ?? canvas.gameObject.AddComponent<AlyxPanelGraphic>();
            shell.color = Color.white;
            shell.raycastTarget = false;
            shell.HeaderHeight = 128;
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                text.color = AmberUiTheme.Text;
                text.textWrappingMode = TextWrappingModes.Normal;
            }
            foreach (var fill in root.GetComponentsInChildren<Image>(true))
                if (fill.GetComponent<Selectable>() == null && fill.GetComponentInParent<Button>() == null)
                    fill.color = AmberUiTheme.Surface;
            foreach (var button in root.GetComponentsInChildren<Button>(true)) AmberUiTheme.StyleControl(button);
        });
        Edit("Assets/_GAME/Prefabs/UI/Curved Part Screen.prefab", root =>
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/_GAME/0_Scripts/UI/CurvedScreenDropdown.cs");
            foreach (var dropdown in root.GetComponentsInChildren<TMP_Dropdown>(true))
            {
                if (dropdown is CurvedScreenDropdown) continue;
                var serialized = new SerializedObject(dropdown);
                serialized.FindProperty("m_Script").objectReferenceValue = script;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        });
        AssetDatabase.SaveAssets();
    }

    private static void Edit(string path, Action<GameObject> edit)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
#endif
