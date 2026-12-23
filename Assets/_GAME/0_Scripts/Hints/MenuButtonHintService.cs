using System;
using System.Collections.Generic;
using Zenject;

public sealed class MenuButtonHintRequest : IAppEvent
{
    public string EventId => nameof(MenuButtonHintRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public readonly string[] Targets;
    public MenuButtonHintRequest(string[] targets) => Targets = targets;
}

public sealed class MenuButtonHintService : IInitializable, IDisposable
{
    private readonly IEventBus _bus;
    private readonly HashSet<string> _targets = new(StringComparer.Ordinal);
    private IDisposable _subscription;
    public event Action Changed;
    public MenuButtonHintService(IEventBus bus) => _bus = bus;
    public bool IsHighlighted(string id) => !string.IsNullOrEmpty(id) && _targets.Contains(id);

    public void Initialize()
    {
        if (_subscription != null) return;
        _subscription = _bus.Subscribe<MenuButtonHintRequest>(request =>
        {
            _targets.Clear();
            if (request.Targets != null)
                foreach (var id in request.Targets)
                    if (!string.IsNullOrEmpty(id)) _targets.Add(id);
            Changed?.Invoke();
        });
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
        _targets.Clear();
        Changed?.Invoke();
    }
}
