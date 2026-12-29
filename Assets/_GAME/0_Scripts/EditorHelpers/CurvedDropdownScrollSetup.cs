#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class CurvedDropdownScrollSetup
{
    [MenuItem("Tools/BAS VR/UI/Fix curved dropdown scrolling")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Edit Mode only.");
        const string path = "Assets/_GAME/Prefabs/UI/Curved Part Screen.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            foreach (var dropdown in root.GetComponentsInChildren<CurvedScreenDropdown>(true))
            {
                var scroll = dropdown.template.GetComponent<ScrollRect>();
                ReplaceScript(scroll, "CurvedScreenScrollRect");
                scroll = dropdown.template.GetComponent<ScrollRect>();
                var barObject = scroll.verticalScrollbar.gameObject;
                ReplaceScript(scroll.verticalScrollbar, "CurvedScreenScrollbar");
                scroll.verticalScrollbar = barObject.GetComponent<Scrollbar>();

                scroll.horizontal = false;
                scroll.vertical = true;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.inertia = false;
                scroll.scrollSensitivity = 20;
                scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
                scroll.verticalScrollbarSpacing = 0;
                scroll.viewport.anchorMin = Vector2.zero;
                scroll.viewport.anchorMax = Vector2.one;
                scroll.viewport.offsetMin = Vector2.zero;
                scroll.viewport.offsetMax = new Vector2(-32, 0);
                scroll.content.anchoredPosition = Vector2.zero;

                // The curved screen renders to a depth-only texture with no stencil.
                // Rectangular shader clipping works there and also filters hidden UI hits.
                var stencilMask = scroll.viewport.GetComponent<Mask>();
                if (stencilMask != null) UnityEngine.Object.DestroyImmediate(stencilMask);
                var clip = scroll.viewport.GetComponent<RectMask2D>() ?? scroll.viewport.gameObject.AddComponent<RectMask2D>();
                clip.padding = Vector4.zero;
                clip.softness = Vector2Int.zero;
                var viewportGraphic = scroll.viewport.GetComponent<Image>();
                if (viewportGraphic != null) viewportGraphic.color = Color.clear;

                var bar = scroll.verticalScrollbar;
                bar.direction = Scrollbar.Direction.BottomToTop;
                var rect = (RectTransform)bar.transform;
                rect.anchorMin = new Vector2(1, 0);
                rect.anchorMax = Vector2.one;
                rect.pivot = Vector2.one;
                rect.sizeDelta = new Vector2(28, 0);
                rect.anchoredPosition = Vector2.zero;
                var area = (RectTransform)bar.handleRect.parent;
                area.offsetMin = new Vector2(4, 4);
                area.offsetMax = new Vector2(-4, -4);
                bar.handleRect.sizeDelta = Vector2.zero;
                bar.handleRect.anchoredPosition = Vector2.zero;
                bar.SetValueWithoutNotify(1);
                bar.size = 1;
                bar.handleRect.anchorMin = Vector2.zero;
                bar.handleRect.anchorMax = Vector2.one;
                scroll.content.anchoredPosition = Vector2.zero;
                var navigation = bar.navigation;
                navigation.mode = Navigation.Mode.None;
                bar.navigation = navigation;
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void ReplaceScript(Component component, string name)
    {
        var script = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/_GAME/0_Scripts/UI/" + name + ".cs");
        if (!component || !script) throw new InvalidOperationException("Missing dropdown component: " + name);
        var data = new SerializedObject(component);
        data.FindProperty("m_Script").objectReferenceValue = script;
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
#endif
