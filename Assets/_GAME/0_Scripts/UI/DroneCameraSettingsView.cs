using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class DroneCameraSettingsView : MonoBehaviour
{
    [SerializeField] private Toggle lockToggle;
    private IEventBus _bus;
    private IDroneCameraSettings _settings;

    [Inject]
    public void Construct(IEventBus bus, IDroneCameraSettings settings)
    {
        _bus = bus;
        _settings = settings;
        settings.Changed += Refresh;
        Refresh(settings.Locked);
    }

    private void Awake() => lockToggle.onValueChanged.AddListener(SetLocked);
    private void OnEnable() { if (_settings != null) Refresh(_settings.Locked); }
    private void SetLocked(bool locked) => _bus.Publish(new SetDroneCameraLockedRequest { Locked = locked });
    private void Refresh(bool locked) => lockToggle.SetIsOnWithoutNotify(locked);
    private void OnDestroy()
    {
        if (_settings != null) _settings.Changed -= Refresh;
        lockToggle.onValueChanged.RemoveListener(SetLocked);
    }
}
