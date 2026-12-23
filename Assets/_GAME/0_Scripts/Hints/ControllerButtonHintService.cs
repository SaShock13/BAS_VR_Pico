using System;
using UnityEngine.InputSystem;
using Zenject;

public sealed class ControllerButtonHintService : IControllerButtonHintService, IInitializable, IDisposable
{
    private readonly IEventBus _events;
    private IDisposable _requestSubscription;
    private IDisposable _menuSubscription;
    private InputAction _action;
    private InputAction _menuAction;
    private uint _menuMask;
    private uint _requested;
    private bool _partsMenuVisible;
    public event Action<ControllerButtonHintId> Changed;

    private uint CurrentMask => _partsMenuVisible
        ? _requested & ~_menuMask : _requested;
    public ControllerButtonHintId CurrentButton => ControllerButtonActionResolver.First(CurrentMask);
    public bool IsHighlighted(ControllerButtonHintId button) =>
        (CurrentMask & ControllerButtonActionResolver.Mask(button)) != 0;

    public ControllerButtonHintService(IEventBus events) => _events = events;

    public void Initialize()
    {
        if (_requestSubscription != null)
            return;
        _requestSubscription = _events.Subscribe<ControllerButtonHintRequest>(request =>
        {
            uint previous = CurrentMask;
            _action = request.Action;
            _requested = ControllerButtonActionResolver.Resolve(_action);
            NotifyChanged(previous);
        });
        _menuSubscription = _events.Subscribe<PartsMenuVisibilityChangedEvent>(menu =>
        {
            uint previous = CurrentMask;
            _partsMenuVisible = menu.IsVisible;
            _menuAction = menu.MenuAction;
            _menuMask = _menuAction != null ? ControllerButtonActionResolver.Resolve(_menuAction)
                : ControllerButtonActionResolver.Mask(ControllerButtonHintId.PartsMenu);
            NotifyChanged(previous);
        });
        InputSystem.onActionChange += OnActionChange;
    }

    private void OnActionChange(object changed, InputActionChange change)
    {
        if (change != InputActionChange.BoundControlsChanged)
            return;
        if (!Affects(_action, changed) && !Affects(_menuAction, changed))
            return;
        uint previous = CurrentMask;
        _requested = ControllerButtonActionResolver.Resolve(_action);
        if (_menuAction != null) _menuMask = ControllerButtonActionResolver.Resolve(_menuAction);
        NotifyChanged(previous);
    }

    private static bool Affects(InputAction action, object changed)
    {
        if (action == null) return false;
        var map = action.actionMap;
        return ReferenceEquals(changed, action) || (map != null &&
            (ReferenceEquals(changed, map) || ReferenceEquals(changed, map.asset)));
    }

    private void NotifyChanged(uint previous)
    {
        if (previous != CurrentMask)
            Changed?.Invoke(CurrentButton);
    }

    public void Dispose()
    {
        _requestSubscription?.Dispose();
        _menuSubscription?.Dispose();
        _requestSubscription = _menuSubscription = null;
        InputSystem.onActionChange -= OnActionChange;
        uint previous = CurrentMask;
        _action = _menuAction = null;
        _requested = 0;
        _menuMask = 0;
        _partsMenuVisible = false;
        NotifyChanged(previous);
    }
}
