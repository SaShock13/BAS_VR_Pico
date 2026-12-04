using System;
using UnityEngine;
using Zenject;

public sealed class SetDroneCameraLockedRequest : IAppEvent
{
    public string EventId => nameof(SetDroneCameraLockedRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool Locked;
}

public interface IDroneCameraSettings
{
    bool Locked { get; }
    event Action<bool> Changed;
}

public sealed class DroneCameraSettings : IDroneCameraSettings, IInitializable, IDisposable
{
    private const string Key = "Flight.DroneCameraLocked";
    private readonly IEventBus _bus;
    private IDisposable _subscription;
    public bool Locked { get; private set; }
    public event Action<bool> Changed;

    public DroneCameraSettings(IEventBus bus)
    {
        _bus = bus;
        Locked = PlayerPrefs.GetInt(Key, 0) != 0;
    }

    public void Initialize() => _subscription = _bus.Subscribe<SetDroneCameraLockedRequest>(request =>
    {
        if (Locked == request.Locked) return;
        Locked = request.Locked;
        PlayerPrefs.SetInt(Key, Locked ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke(Locked);
    });

    public void Dispose() => _subscription?.Dispose();
}
