using System;
using Unity.XR.PXR;
using UnityEngine;
using Zenject;

public sealed class SetHandTrackingWarningHiddenRequest : IAppEvent
{
    public string EventId => nameof(SetHandTrackingWarningHiddenRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool Hidden;
}

public sealed class HandTrackingWarning : IInitializable, IDisposable
{
    private const string PreferenceKey = "Input.HideExperimentalHandTrackingWarning";
    private const string Message = "Режим отслеживания рук ЭКСПЕРИМЕНТАЛЬНЫЙ. Взаимодействие может работать не идеально.";
    private static bool _handsActive;

    private readonly IEventBus _events;
    private readonly INotificationService _notifications;
    private IDisposable _subscription;

    public bool Hidden { get; private set; }
    public event Action<bool> Changed;

    public HandTrackingWarning(IEventBus events, INotificationService notifications)
    {
        _events = events;
        _notifications = notifications;
        Hidden = PlayerPrefs.GetInt(PreferenceKey, 0) != 0;
    }

    public void Initialize()
    {
        _subscription = _events.Subscribe<SetHandTrackingWarningHiddenRequest>(request => SetHidden(request.Hidden));
        if (Application.platform == RuntimePlatform.Android)
        {
            PXR_Plugin.System.InputDeviceChanged += OnInputDeviceChanged;
            OnInputDeviceChanged((int)PXR_HandTracking.GetActiveInputDevice());
        }
    }

    private void OnInputDeviceChanged(int device)
    {
        bool handsActive = device == (int)ActiveInputDevice.HandTrackingActive;
        if (_handsActive == handsActive)
            return;

        _handsActive = handsActive;
        if (handsActive && !Hidden)
            _notifications.Warning(Message, 6f);
    }

    private void SetHidden(bool hidden)
    {
        if (Hidden == hidden)
            return;

        Hidden = hidden;
        PlayerPrefs.SetInt(PreferenceKey, hidden ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke(hidden);
    }

    public void Dispose()
    {
        if (Application.platform == RuntimePlatform.Android)
            PXR_Plugin.System.InputDeviceChanged -= OnInputDeviceChanged;
        _subscription?.Dispose();
    }
}
