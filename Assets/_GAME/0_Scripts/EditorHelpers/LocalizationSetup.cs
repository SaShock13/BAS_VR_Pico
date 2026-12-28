#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class LocalizationSetup
{
    public const string Root = "Assets/_GAME/Localization";
    private static readonly string[] Codes = { "ru", "en", "zh-Hans" };
    private static readonly string[] MenuScenes = { "Assets/Scenes/BootMenu.unity",
        "Assets/Scenes/ConstructorScene/AssemblyCoreScene.unity", "Assets/Scenes/FlightScenes/FlightCoreScene.unity" };

    public static List<string[]> ReadTranslations() => File.ReadAllLines(Root + "/Editor/Translations.tsv")
        .Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Split('\t')
            .Select(s => s.Replace("\\n", "\n")).ToArray()).ToList();

    [MenuItem("Tools/BAS VR/Localization/Configure tables and font")]
    public static void ConfigureData()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        EnsureFolder(Root + "/Locales"); EnsureFolder(Root + "/Tables");
        var settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(Root + "/LocalizationSettings.asset");
        if (!settings)
        {
            settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            AssetDatabase.CreateAsset(settings, Root + "/LocalizationSettings.asset");
        }
        LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        var locales = new List<Locale>();
        foreach (var code in Codes)
        {
            string path = Root + "/Locales/" + code + ".asset";
            var locale = AssetDatabase.LoadAssetAtPath<Locale>(path);
            if (!locale) { locale = Locale.CreateLocale(code); AssetDatabase.CreateAsset(locale, path); }
            LocalizationEditorSettings.AddLocale(locale, false);
            locales.Add(locale);
        }
        LocalizationSettings.ProjectLocale = locales[0];
        LocalizationSettings.StartupLocaleSelectors.Clear();
        LocalizationSettings.StartupLocaleSelectors.Add(new BasSavedLocaleSelector());
        EditorUtility.SetDirty(settings);
        var addressables = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
        addressables.BuildAddressablesWithPlayerBuild =
            UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
        EditorUtility.SetDirty(addressables);
        var collection = LocalizationEditorSettings.GetStringTableCollection(BasLocalization.TableName) ??
            LocalizationEditorSettings.CreateStringTableCollection(BasLocalization.TableName, Root + "/Tables", locales);
        var rows = ReadTranslations();
        for (int language = 0; language < Codes.Length; language++)
        {
            var table = collection.GetTable(new LocaleIdentifier(Codes[language])) as StringTable;
            if (!table) table = collection.AddNewTable(new LocaleIdentifier(Codes[language])) as StringTable;
            foreach (var row in rows) table.AddEntry(row[0], row[language + 1]);
            EditorUtility.SetDirty(table);
        }
        collection.SetPreloadTableFlag(true, false);
        EditorUtility.SetDirty(collection.SharedData);
        EditorUtility.SetDirty(collection);
        ConfigureChineseFont(rows);
        AssetDatabase.SaveAssets();
        Debug.Log("Localization: " + rows.Count + " entries, ru/en/zh-Hans.");
    }

    private static void ConfigureChineseFont(List<string[]> rows)
    {
        string path = Root + "/Fonts/ChineseFallback.asset";
        var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (!asset)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/NotoSansCJKsc-Regular.otf");
            if (!font) throw new InvalidOperationException("Import Noto Sans CJK SC first.");
            asset = TMP_FontAsset.CreateFontAsset(font, 48, 5, GlyphRenderMode.SDFAA, 2048, 2048,
                AtlasPopulationMode.Dynamic, true);
            asset.name = "ChineseFallback";
            string characters = new string(string.Concat(rows.Select(r => r[3])).Concat("简体中文")
                .Where(c => c >= '\u3000' && c <= '\uFFEF').Distinct().OrderBy(c => c).ToArray());
            if (!asset.TryAddCharacters(characters, out string missing))
                throw new InvalidOperationException("Missing Chinese glyphs: " + missing);
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            asset.isMultiAtlasTexturesEnabled = false;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (var texture in asset.atlasTextures) if (texture) AssetDatabase.AddObjectToAsset(texture, asset);
            EditorUtility.SetDirty(asset);
        }
        if (!TMP_Settings.fallbackFontAssets.Contains(asset)) TMP_Settings.fallbackFontAssets.Add(asset);
        EditorUtility.SetDirty(TMP_Settings.instance);
    }

    [MenuItem("Tools/BAS VR/Localization/Configure menus and text bindings")]
    public static void ConfigureUI()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var known = new HashSet<string>(ReadTranslations().Select(r => r[1]));
        // Prefab contents are edited through Unity; nested prefab relationships are preserved.
        foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_GAME/Prefabs" })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/UI/") ||
                p.EndsWith("/NotificationSystem.prefab") || p.EndsWith("/WorldHint.prefab") || p.EndsWith("/WorldNotification.prefab")))
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (BindTexts(root, known) > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        var original = SceneManager.GetActiveScene();
        try
        {
            foreach (var path in EditorBuildSettings.scenes.Select(s => s.path).Distinct())
            {
                var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    int count = 0;
                    if (MenuScenes.Contains(path))
                        foreach (var view in Components<GraphicsSettingsPageView>(scene)) BuildLanguagePage(view);
                    foreach (var root in scene.GetRootGameObjects()) count += BindTexts(root, known);
                    if (count > 0 || MenuScenes.Contains(path))
                    {
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path);
                    }
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
        }
        finally { if (original.isLoaded) SceneManager.SetActiveScene(original); }
        AssetDatabase.SaveAssets();
    }

    private static int BindTexts(GameObject root, HashSet<string> known)
    {
        int count = 0;
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!known.Contains(text.text) || text.text.Length <= 1) continue;
            if (IsUserText(text))
            {
                var existing = text.GetComponent<LocalizedGameText>();
                if (existing) { Object.DestroyImmediate(existing); count++; }
                continue;
            }
            // Text entered by the player is not a localization key.
            var input = text.GetComponentInParent<TMP_InputField>(true);
            if (input && input.textComponent == text) continue;
            // Dropdown caption/item labels are controlled by TMP_Dropdown, not by a static binding.
            if (text.GetComponentInParent<TMP_Dropdown>(true)) continue;
            var binding = text.GetComponent<LocalizedGameText>() ?? text.gameObject.AddComponent<LocalizedGameText>();
            var so = new SerializedObject(binding);
            so.FindProperty("sourceText").stringValue = text.text;
            so.ApplyModifiedPropertiesWithoutUndo();
            count++;
        }
        foreach (var dropdown in root.GetComponentsInChildren<TMP_Dropdown>(true))
        {
            if (!dropdown.options.Any(o => known.Contains(o.text))) continue;
            var binding = dropdown.GetComponent<LocalizedGameDropdown>() ?? dropdown.gameObject.AddComponent<LocalizedGameDropdown>();
            var so = new SerializedObject(binding); var options = so.FindProperty("sourceOptions");
            options.arraySize = dropdown.options.Count;
            for (int i = 0; i < options.arraySize; i++) options.GetArrayElementAtIndex(i).stringValue = dropdown.options[i].text;
            so.ApplyModifiedPropertiesWithoutUndo(); count++;
        }
        return count;
    }

    private static bool IsUserText(TMP_Text text)
    {
        var drone = text.GetComponentInParent<DronePanelUI>(true);
        if (drone && new SerializedObject(drone).FindProperty("name").objectReferenceValue == text) return true;
        var garage = text.GetComponentInParent<GarageDronePanel>(true);
        if (garage && new SerializedObject(garage).FindProperty("droneName").objectReferenceValue == text) return true;
        var menu = text.GetComponentInParent<StartMenu>(true);
        if (!menu) return false;
        var rows = new SerializedObject(menu).FindProperty("savedRows");
        for (int i = 0; i < rows.arraySize; i++)
            if (rows.GetArrayElementAtIndex(i).objectReferenceValue is Button button && text.transform.IsChildOf(button.transform)) return true;
        return false;
    }

    private static T[] Components<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
        .SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

    private static void BuildLanguagePage(GraphicsSettingsPageView view)
    {
        var data = new SerializedObject(view);
        if (data.FindProperty("languagePage").objectReferenceValue is GameObject existingPage)
        {
            foreach (var button in existingPage.GetComponentsInChildren<Button>(true))
                if (button.TryGetComponent<MenuTooltip>(out var tooltip)) tooltip.Configure(button.GetComponentInChildren<TMP_Text>(true).text);
            var existingEntry = existingPage.transform.parent.Find("Language");
            if (existingEntry && existingEntry.TryGetComponent<MenuTooltip>(out var entryTooltip)) entryTooltip.Configure("Выберите язык");
            return;
        }
        var controls = data.FindProperty("settingsControls");
        var entries = Enumerable.Range(0, controls.arraySize).Select(i => controls.GetArrayElementAtIndex(i).objectReferenceValue as GameObject)
            .Where(x => x).OrderByDescending(x => ((RectTransform)x.transform).anchoredPosition.y).ToList();
        var back = entries.Last(x => x.GetComponent<Button>() && (x.name == "Back" || x.name == "Cancel" || x.name == "Назад"));
        var page = new GameObject("LanguagePage", typeof(RectTransform));
        page.transform.SetParent(back.transform.parent, false);
        Place((RectTransform)page.transform, 0, new Vector2(740, 450));
        var title = Object.Instantiate(back.GetComponentInChildren<TMP_Text>(true), page.transform, false);
        title.text = "Выберите язык"; title.raycastTarget = false;
        Place(title.rectTransform, 185, new Vector2(720, 55));
        var russian = Button(back, page.transform, "Russian", "Русский", 100);
        var english = Button(back, page.transform, "English", "English", 20);
        var chinese = Button(back, page.transform, "ChineseSimplified", "简体中文", -60);
        var close = Button(back, page.transform, "Back", "Назад", -170);
        UnityEventTools.AddPersistentListener(close.onClick, view.CloseLanguage);
        var binding = page.AddComponent<LanguageSettingsView>(); var fields = new SerializedObject(binding);
        fields.FindProperty("russian").objectReferenceValue = russian;
        fields.FindProperty("english").objectReferenceValue = english;
        fields.FindProperty("chinese").objectReferenceValue = chinese;
        fields.ApplyModifiedPropertiesWithoutUndo();
        var entry = Button(back, back.transform.parent, "Language", "Язык", 0).gameObject;
        UnityEventTools.AddPersistentListener(entry.GetComponent<Button>().onClick, view.OpenLanguage);
        float top = ((RectTransform)entries.First().transform).anchoredPosition.y;
        float bottom = data.FindProperty("controllerChoiceY").floatValue;
        entries.Insert(entries.Count - 1, entry);
        float spacing = (top - bottom) / entries.Count;
        for (int i = 0; i < entries.Count; i++)
            Place((RectTransform)entries[i].transform, top - i * spacing, new Vector2(650, Mathf.Min(46, spacing - 4)));
        controls.arraySize = entries.Count;
        for (int i = 0; i < entries.Count; i++) controls.GetArrayElementAtIndex(i).objectReferenceValue = entries[i];
        data.FindProperty("languagePage").objectReferenceValue = page;
        data.ApplyModifiedPropertiesWithoutUndo();
        page.SetActive(false);
    }

    private static Button Button(GameObject template, Transform parent, string name, string text, float y)
    {
        var item = Object.Instantiate(template, parent, false); item.name = name;
        item.GetComponentInChildren<TMP_Text>(true).text = text;
        if (item.TryGetComponent<MenuTooltip>(out var tooltip)) tooltip.Configure(text);
        Place((RectTransform)item.transform, y, new Vector2(700, 58));
        var button = item.GetComponent<Button>(); button.onClick = new Button.ButtonClickedEvent();
        item.SetActive(true); return button;
    }
    private static void Place(RectTransform rect, float y, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(0, y); rect.sizeDelta = size;
    }
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
    }
}
#endif
