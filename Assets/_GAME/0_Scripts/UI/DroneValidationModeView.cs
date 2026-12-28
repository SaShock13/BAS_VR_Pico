using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class DroneValidationModeView : MonoBehaviour
{
    private Button _button;
    private TMP_Text _label;

    private void Awake()
    {
        _button = GetComponent<Button>();
        _label = GetComponentInChildren<TMP_Text>(true);
    }

    private void OnEnable()
    {
        _button.onClick.AddListener(ToggleMode);
        DroneValidationSettings.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        _button.onClick.RemoveListener(ToggleMode);
        DroneValidationSettings.Changed -= Refresh;
    }

    private static void ToggleMode() =>
        DroneValidationSettings.SetFullValidation(!DroneValidationSettings.FullValidation);

    private void Refresh() => LocalizedGameText.Set(_label, DroneValidationSettings.FullValidation
        ? "Валидация: полная"
        : "Валидация: простая");
}
