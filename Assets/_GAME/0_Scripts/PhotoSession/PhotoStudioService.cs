using System;
using Zenject;

// Scene application handler. Views publish intent through the same scene EventBus.
public sealed class PhotoStudioService : IInitializable, IDisposable
{
    private readonly IEventBus _bus;
    private readonly PhotoStudioView _view;
    private IDisposable _subscription;
    public PhotoStudioService(IEventBus bus, PhotoStudioView view) { _bus = bus; _view = view; }
    public void Initialize() => _subscription = _bus.Subscribe<PhotoStudioRequest>(_view.Apply);
    public void Dispose() => _subscription?.Dispose();
}
