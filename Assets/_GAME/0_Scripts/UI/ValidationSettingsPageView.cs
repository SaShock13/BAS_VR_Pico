using UnityEngine;
using UnityEngine.UI;

public sealed class ValidationSettingsPageView : MonoBehaviour
{
    [SerializeField] private Toggle fullValidation;
    [SerializeField] private Toggle geometryValidation;

    private void OnEnable()
    {
        fullValidation.onValueChanged.AddListener(DroneValidationSettings.SetFullValidation);
        geometryValidation.onValueChanged.AddListener(DroneValidationSettings.SetGeometryValidation);
        DroneValidationSettings.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        fullValidation.onValueChanged.RemoveListener(DroneValidationSettings.SetFullValidation);
        geometryValidation.onValueChanged.RemoveListener(DroneValidationSettings.SetGeometryValidation);
        DroneValidationSettings.Changed -= Refresh;
    }

    private void Refresh()
    {
        fullValidation.SetIsOnWithoutNotify(DroneValidationSettings.FullValidation);
        geometryValidation.SetIsOnWithoutNotify(DroneValidationSettings.GeometryValidation);
    }
}
