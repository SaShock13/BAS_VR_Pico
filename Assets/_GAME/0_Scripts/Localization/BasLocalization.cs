using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;
using Zenject;

[Serializable]
[UnityEngine.Scripting.Preserve]
public sealed class BasSavedLocaleSelector : IStartupLocaleSelector
{
    public Locale GetStartupLocale(ILocalesProvider availableLocales) =>
        availableLocales.GetLocale(PlayerPrefs.GetString(BasLocalization.PreferenceKey, "ru")) ??
        availableLocales.GetLocale("ru");
}

public sealed class SetLanguageRequest : IAppEvent
{
    public string EventId => nameof(SetLanguageRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Code;
}

public sealed class LocalizationService : IInitializable, IDisposable
{
    private readonly IEventBus events;
    private IDisposable subscription;
    public LocalizationService(IEventBus events) => this.events = events;
    public void Initialize()
    {
        subscription = events.Subscribe<SetLanguageRequest>(e => BasLocalization.Select(e.Code));
        BasLocalization.Initialize();
    }
    public void Dispose() => subscription?.Dispose();
}

// Migration adapter: Russian source strings identify entries in the Unity String Table.
// Domain data, saved names and mission identifiers stay in their original form.
public static class BasLocalization
{
    public const string PreferenceKey = "BAS_VR.Language";
    public const string TableName = "GameText";
    public static event Action Changed;
    public static string LanguageCode { get; private set; } = "ru";
    public static bool Ready { get; private set; }
    public static int Version { get; private set; }
    private static Task initialization;
    private static StringTable sourceTable, selectedTable;
    private static readonly Dictionary<string, long> keys = new(StringComparer.Ordinal);
    private static readonly List<(Regex pattern, Regex fragment, long key, int count)> templates = new();
    private static Regex fragments;
    private static int revision;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        Changed = null;
        initialization = null;
        Ready = false;
        LanguageCode = "ru";
        sourceTable = selectedTable = null;
        keys.Clear(); templates.Clear(); fragments = null; revision = 0; Version = 0;
    }

    public static async void Initialize()
    {
        try { await EnsureInitialized(); }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    public static Task EnsureInitialized() => initialization ??= Load();

    private static async Task Load()
    {
        await LocalizationSettings.InitializationOperation.Task;
        var source = LocalizationSettings.StringDatabase.GetTableAsync(TableName,
            LocalizationSettings.AvailableLocales.GetLocale("ru"));
        await source.Task;
        if (source.Status != AsyncOperationStatus.Succeeded || source.Result == null)
            throw new InvalidOperationException("Russian localization table could not be loaded.");
        sourceTable = source.Result;
        foreach (var pair in sourceTable)
        {
            string value = pair.Value.LocalizedValue;
            if (string.IsNullOrEmpty(value)) continue;
            keys[value] = pair.Key;
            var matches = Regex.Matches(value, @"\{(\d+)\}");
            if (matches.Count == 0) continue;
            string pattern = ""; int offset = 0, count = 0;
            foreach (Match match in matches)
            {
                pattern += Regex.Escape(value.Substring(offset, match.Index - offset));
                int argument = int.Parse(match.Groups[1].Value);
                pattern += "(?<a" + argument + ">.+?)";
                count = Math.Max(count, argument + 1);
                offset = match.Index + match.Length;
            }
            string tail = value.Substring(offset);
            pattern += Regex.Escape(tail);
            bool bounded = value.Substring(0, matches[0].Index).Trim().Length > 0 && tail.Trim().Length > 0;
            templates.Add((new Regex("\\A" + pattern + "\\z"),
                bounded ? new Regex(pattern) : null, pair.Key, count));
        }
        // Long, specific sentences take priority over short labels.
        templates.Sort((a,b) => sourceTable.GetEntry(b.key).LocalizedValue.Length.CompareTo(
            sourceTable.GetEntry(a.key).LocalizedValue.Length));
        string[] phrases = keys.Keys.Where(s => !s.Contains("{"))
            .OrderByDescending(s => s.Length).Select(PhrasePattern).ToArray();
        fragments = phrases.Length == 0 ? null : new Regex(string.Join("|", phrases));
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        await LoadSelected(LocalizationSettings.SelectedLocale ?? LocalizationSettings.ProjectLocale);
    }

    private static async void OnLocaleChanged(Locale locale)
    {
        try { await LoadSelected(locale); }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    private static async Task LoadSelected(Locale locale)
    {
        if (locale == null) return;
        int request = ++revision;
        var operation = LocalizationSettings.StringDatabase.GetTableAsync(TableName, locale);
        await operation.Task;
        if (request != revision) return;
        if (operation.Status != AsyncOperationStatus.Succeeded || operation.Result == null)
            throw new InvalidOperationException("Localization table could not be loaded: " + locale.Identifier.Code);
        selectedTable = operation.Result;
        LanguageCode = locale.Identifier.Code;
        Ready = true;
        Version++;
        Changed?.Invoke();
    }

    public static async void Select(string code)
    {
        if (code != "ru" && code != "en" && code != "zh-Hans") return;
        try
        {
            await EnsureInitialized();
            var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
            if (locale == null) return;
            PlayerPrefs.SetString(PreferenceKey, code);
            PlayerPrefs.Save();
            LocalizationSettings.SelectedLocale = locale;
        }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    private static string Value(long key, string fallback) => selectedTable?.GetEntry(key)?.LocalizedValue ?? fallback;

    private static string PhrasePattern(string value)
    {
        string pattern = Regex.Escape(value);
        if (char.IsLetterOrDigit(value[0])) pattern = @"(?<![\p{L}\p{N}_])" + pattern;
        if (char.IsLetterOrDigit(value[value.Length - 1])) pattern += @"(?![\p{L}\p{N}_])";
        return pattern;
    }

    public static string Translate(string source)
    {
        if (!Ready || LanguageCode == "ru" || string.IsNullOrEmpty(source)) return source;
        if (keys.TryGetValue(source, out long key)) return Value(key, source);
        foreach (var template in templates)
        {
            var match = template.pattern.Match(source);
            if (!match.Success) continue;
            return Format(match, template.key, template.count);
        }
        // Reports combine independently formatted messages on separate lines.
        if (source.Contains("\n")) return string.Join("\n", source.Split('\n').Select(Translate));
        string trimmed = source.Trim();
        if (trimmed.Length > 0 && trimmed.Length != source.Length)
        {
            int start = source.IndexOf(trimmed, StringComparison.Ordinal);
            return source.Substring(0, start) + Translate(trimmed) + source.Substring(start + trimmed.Length);
        }
        if (source.StartsWith("• ", StringComparison.Ordinal)) return "• " + Translate(source.Substring(2));
        foreach (var template in templates)
            if (template.fragment != null)
                source = template.fragment.Replace(source, match => Format(match, template.key, template.count));
        // Compound presentation strings (reports, characteristics) retain their values and markup.
        return fragments == null ? source : fragments.Replace(source, m => Value(keys[m.Value], m.Value));
    }

    private static string Format(Match match, long key, int count)
    {
        object[] arguments = new object[count];
        for (int i = 0; i < arguments.Length; i++)
        {
            string argument = match.Groups["a" + i].Value;
            // Only known built-in values are translated; arbitrary identifiers remain intact.
            arguments[i] = keys.TryGetValue(argument, out long argumentKey) ? Value(argumentKey, argument) : argument;
        }
        return string.Format(Value(key, match.Value), arguments);
    }
}
