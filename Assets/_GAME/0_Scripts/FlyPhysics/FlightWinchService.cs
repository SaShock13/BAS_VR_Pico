using System;
using UnityEngine;
using Zenject;

public sealed class FlightWinchService : IInitializable, IDisposable
{
    private readonly IEventBus _events;
    private IDisposable _subscription;
    private FlightWinch _winch;
    public FlightWinchService(IEventBus events) => _events = events;
    public void Initialize() => _subscription = _events.Subscribe<WinchActionRequest>(OnAction);
    public void Bind(FlightWinch winch) => _winch = winch;
    private void OnAction(WinchActionRequest request)
    {
        if (Time.timeScale > 0f && _winch != null && _winch.isActiveAndEnabled) _winch.Toggle();
    }
    public void Dispose() { _subscription?.Dispose(); _winch = null; }
}
