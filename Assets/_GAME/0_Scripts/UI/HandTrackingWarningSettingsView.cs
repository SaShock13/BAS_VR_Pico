using UnityEngine;
using UnityEngine.UI;
using Zenject;

[RequireComponent(typeof(Toggle))]
public sealed class HandTrackingWarningSettingsView : MonoBehaviour
{
    [SerializeField] private Toggle hideWarning;
    private IEventBus _events;
    private HandTrackingWarning _settings;

    [Inject]
    public void Construct(IEventBus events, HandTrackingWarning settings)
    {
        _events = events;
        _settings = settings;
        _settings.Changed += Refresh;
        Refresh(settings.Hidden);
    }

    private void OnEnable()
    {
        if (_settings != null)
            Refresh(_settings.Hidden);
    }

    private void Awake() => hideWarning.onValueChanged.AddListener(SetHidden);
    private void SetHidden(bool hidden) => _events.Publish(new SetHandTrackingWarningHiddenRequest { Hidden = hidden });
    private void Refresh(bool hidden) => hideWarning.SetIsOnWithoutNotify(hidden);

    private void OnDestroy()
    {
        if (_settings != null)
            _settings.Changed -= Refresh;
        hideWarning.onValueChanged.RemoveListener(SetHidden);
    }
}
