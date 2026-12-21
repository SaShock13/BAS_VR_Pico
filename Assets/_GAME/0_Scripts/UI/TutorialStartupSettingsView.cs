using UnityEngine;
using UnityEngine.UI;

public static class TutorialStartupSettings
{
    private const string Key = "Assembly.StartTutorialOnLoad";

    public static bool Enabled => PlayerPrefs.GetInt(Key, 1) != 0;

    public static void SetEnabled(bool enabled)
    {
        PlayerPrefs.SetInt(Key, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }
}

[RequireComponent(typeof(Toggle))]
public sealed class TutorialStartupSettingsView : MonoBehaviour
{
    private Toggle _toggle;

    private void OnEnable()
    {
        _toggle = GetComponent<Toggle>();
        _toggle.SetIsOnWithoutNotify(TutorialStartupSettings.Enabled);
        _toggle.onValueChanged.AddListener(TutorialStartupSettings.SetEnabled);
    }

    private void OnDisable() =>
        _toggle.onValueChanged.RemoveListener(TutorialStartupSettings.SetEnabled);
}
