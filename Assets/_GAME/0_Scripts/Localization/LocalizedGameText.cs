using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Text))]
public sealed class LocalizedGameText : MonoBehaviour
{
    [SerializeField, TextArea] private string sourceText;
    private TMP_Text target;
    private bool numericFormat;
    private float a, b, c, d;
    private string translatedFormat;
    private string formatLanguage;
    private int appliedVersion = -1;

    public string Source => sourceText;
    private void Awake() => target = GetComponent<TMP_Text>();
    private void OnEnable()
    {
        if (!target) target = GetComponent<TMP_Text>();
        BasLocalization.Changed += Refresh;
        Refresh();
    }
    private void OnDisable() => BasLocalization.Changed -= Refresh;
    private void Refresh()
    {
        if (!target) return;
        appliedVersion = BasLocalization.Version;
        if (!numericFormat) { target.text = BasLocalization.Translate(sourceText); return; }
        if (translatedFormat == null || formatLanguage != BasLocalization.LanguageCode)
        {
            translatedFormat = BasLocalization.Translate(sourceText);
            formatLanguage = BasLocalization.LanguageCode;
        }
        target.SetText(translatedFormat, a, b, c, d);
    }

    public static void Set(TMP_Text target, string source)
    {
        if (!target) return;
        if (!target.TryGetComponent<LocalizedGameText>(out var binding))
        {
            // Assign first so OnEnable does not briefly clear an existing label.
            target.text = source;
            binding = target.gameObject.AddComponent<LocalizedGameText>();
        }
        if (!binding.numericFormat && binding.sourceText == source && binding.appliedVersion == BasLocalization.Version) return;
        binding.sourceText = source;
        binding.numericFormat = false;
        binding.target = target;
        binding.Refresh();
    }
    public static void SetFormat(TMP_Text target, string format, float a, float b = 0, float c = 0, float d = 0)
    {
        if (!target) return;
        var binding = target.GetComponent<LocalizedGameText>() ?? target.gameObject.AddComponent<LocalizedGameText>();
        if (binding.sourceText != format) binding.translatedFormat = null;
        binding.sourceText = format;
        binding.target = target;
        binding.numericFormat = true;
        binding.a = a; binding.b = b; binding.c = c; binding.d = d;
        binding.Refresh();
    }
    public static void Append(TMP_Text target, string source)
    {
        if (!target) return;
        var binding = target.GetComponent<LocalizedGameText>();
        Set(target, (binding ? binding.sourceText : target.text) + source);
    }
}
