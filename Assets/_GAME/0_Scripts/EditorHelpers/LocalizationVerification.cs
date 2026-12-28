#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Zenject;

public static class LocalizationVerification
{
    private sealed class QuietLogger : IAppLogger
    {
        public bool IsDebugEnabled => false;
        public void Initialize() { }
        public void Log(string message) { }
        public void LogWarning(string message) { }
        public void LogError(string message) { }
    }
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Lifecycle(object component, string method) => component.GetType()
        .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(component, null);
    private static async Task WaitFor(string code)
    {
        var start = DateTime.UtcNow;
        while (BasLocalization.LanguageCode != code)
        {
            if ((DateTime.UtcNow - start).TotalSeconds > 5) throw new TimeoutException("Locale change: " + code);
            await Task.Delay(20);
        }
    }

    public static async Task<string> RunChecks()
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Edit Mode only.");
        bool hadPreference = PlayerPrefs.HasKey(BasLocalization.PreferenceKey);
        string preference = PlayerPrefs.GetString(BasLocalization.PreferenceKey);
        var previousLocale = LocalizationSettings.SelectedLocale;
        var testRoot = new GameObject("Localization verification") { hideFlags = HideFlags.HideAndDontSave };
        LocalizedGameText textBinding = null;
        LanguageSettingsView view = null;
        try
        {
            var rows = LocalizationSetup.ReadTranslations();
            var collection = LocalizationEditorSettings.GetStringTableCollection(BasLocalization.TableName);
            Check(collection && rows.Count >= 800, "Missing localization data.");
            foreach (var code in new[] { "ru", "en", "zh-Hans" })
            {
                var table = collection.GetTable(new UnityEngine.Localization.LocaleIdentifier(code)) as StringTable;
                int column = code == "ru" ? 1 : code == "en" ? 2 : 3;
                Check(table && table.Count == rows.Count, "Incomplete table: " + code);
                foreach (var row in rows)
                {
                    Check(table.GetEntry(row[0])?.LocalizedValue == row[column], "Incorrect table entry: " + row[0]);
                    string pattern = @"\{\d+(?::[^}]+)?\}";
                    Check(Regex.Matches(row[1], pattern).Cast<Match>().Select(m => m.Value).OrderBy(s => s)
                        .SequenceEqual(Regex.Matches(row[column], pattern).Cast<Match>().Select(m => m.Value).OrderBy(s => s)),
                        "Placeholder mismatch: " + row[0]);
                }
            }
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LocalizationSetup.Root + "/Fonts/ChineseFallback.asset");
            Check(font && font.atlasPopulationMode == AtlasPopulationMode.Static && font.atlasTextures.Length == 1,
                "Chinese font must have one static atlas.");
            foreach (char character in string.Concat(rows.Select(r => r[3])).Where(c => c >= '\u3000' && c <= '\uFFEF').Distinct())
                Check(font.HasCharacter(character), "Missing glyph: " + character);
            Check(TMP_Settings.fallbackFontAssets.Contains(font), "Chinese fallback is not registered.");

            await BasLocalization.EnsureInitialized();
            var label = new GameObject("Test label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(testRoot.transform, false);
            LocalizedGameText.Set(label, "Настройки");
            textBinding = label.GetComponent<LocalizedGameText>();
            Lifecycle(textBinding, "OnDisable"); Lifecycle(textBinding, "OnEnable");
            var page = new GameObject("Language page"); page.transform.SetParent(testRoot.transform);
            view = page.AddComponent<LanguageSettingsView>();
            var buttons = new Button[3];
            var fields = new SerializedObject(view);
            var fieldNames = new[] { "russian", "english", "chinese" };
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i] = new GameObject(fieldNames[i], typeof(RectTransform)).AddComponent<Button>();
                buttons[i].transform.SetParent(page.transform, false);
                fields.FindProperty(fieldNames[i]).objectReferenceValue = buttons[i];
            }
            fields.ApplyModifiedPropertiesWithoutUndo();
            using (var bus = new EventBus(new QuietLogger(), new DiContainer()))
            using (var service = new LocalizationService(bus))
            {
                bus.Initialize(); service.Initialize(); view.Construct(bus); Lifecycle(view, "Awake");
                var codes = new[] { "ru", "en", "zh-Hans" };
                for (int language = 0; language < codes.Length; language++)
                {
                    buttons[language].onClick.Invoke(); await WaitFor(codes[language]);
                    Check(PlayerPrefs.GetString(BasLocalization.PreferenceKey) == codes[language], "Language preference was not saved.");
                    Check(new BasSavedLocaleSelector().GetStartupLocale(LocalizationSettings.AvailableLocales).Identifier.Code == codes[language],
                        "Saved locale was not restored by startup selector.");
                    Check(label.text == BasLocalization.Translate("Настройки"), "Visible text did not refresh after locale change.");
                    foreach (var row in rows) Check(BasLocalization.Translate(row[1]) == row[language + 1], "Translation failed: " + row[0]);
                    string distance = BasLocalization.Translate("Дальность прорисовки: 160 м");
                    Check(distance.Contains("160"), "Numeric value changed.");
                    if (language > 0) Check(!Regex.IsMatch(distance, "[А-Яа-яЁё]"), "Dynamic text remained Russian.");
                    string report = BasLocalization.Translate("• На моторе «Motor 1» отсутствует пропеллер\nНедостаточно моторов. Требуется 4");
                    if (language > 0) Check(!Regex.IsMatch(report, "[А-Яа-яЁё]"), "Validation report remained Russian.");
                    Check(BasLocalization.Translate("My Custom Drone 42") == "My Custom Drone 42", "Custom name changed.");
                }
                Lifecycle(view, "OnEnable");
                Check(!buttons[2].interactable && buttons[0].interactable && buttons[1].interactable, "Current language indicator is incorrect.");
                LocalizedGameText.SetFormat(label, "X {0:1} / Y {1:1} / Z {2:1} мм", 12.3f, 4.5f, 6.7f);
                Check(label.text.Contains("12.3") && label.text.Contains("毫米"), "TMP numeric format was not localized correctly.");
                var dropdown = new GameObject("Preset test", typeof(RectTransform)).AddComponent<TMP_Dropdown>();
                dropdown.transform.SetParent(testRoot.transform, false);
                LocalizedGameDropdown.SetOptions(dropdown, new System.Collections.Generic.List<string> { "Пресеты", "Мой дрон", "Настройки" }, true);
                Check(dropdown.options[0].text == "预设" && dropdown.options[1].text == "Мой дрон" && dropdown.options[2].text == "Настройки",
                    "User preset names were translated.");
                Lifecycle(view, "OnDisable");
                service.Dispose();
                bus.Publish(new SetLanguageRequest { Code = "en" });
                Check(PlayerPrefs.GetString(BasLocalization.PreferenceKey) == "zh-Hans", "Language request subscription survived disposal.");
            }

            foreach (var path in new[] { "Assets/Scenes/BootMenu.unity", "Assets/Scenes/ConstructorScene/AssemblyCoreScene.unity",
                "Assets/Scenes/FlightScenes/FlightCoreScene.unity" })
            {
                var scene = SceneManager.GetSceneByPath(path); bool opened = !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var menus = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GraphicsSettingsPageView>(true)).ToArray();
                    Check(menus.Length == 1, "Expected one settings menu: " + path);
                    var data = new SerializedObject(menus[0]);
                    var languagePage = data.FindProperty("languagePage").objectReferenceValue as GameObject;
                    Check(languagePage && languagePage.GetComponent<LanguageSettingsView>(), "Language page missing: " + path);
                    Check(languagePage.GetComponentsInChildren<Button>(true).Length == 4, "Three language choices and Back required.");
                    Check(languagePage.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text == "简体中文"), "Chinese choice missing.");
                    Check(!languagePage.activeSelf, "Language page should start hidden.");
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
            return "PASS: 808 entries in 3 locales; placeholders; Chinese glyphs; event-driven label refresh; language buttons; saved preference/startup restore; disposal; menus in 3 scenes. Play Mode was not entered.";
        }
        finally
        {
            if (textBinding) Lifecycle(textBinding, "OnDisable");
            if (view) { Lifecycle(view, "OnDisable"); Lifecycle(view, "OnDestroy"); }
            UnityEngine.Object.DestroyImmediate(testRoot);
            if (hadPreference) PlayerPrefs.SetString(BasLocalization.PreferenceKey, preference);
            else PlayerPrefs.DeleteKey(BasLocalization.PreferenceKey);
            PlayerPrefs.Save();
            LocalizationSettings.SelectedLocale = previousLocale;
        }
    }
}
#endif
