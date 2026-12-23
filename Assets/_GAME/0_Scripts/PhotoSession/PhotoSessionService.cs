using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public sealed class PhotoSessionService : IInitializable, IDisposable
{
    public const string ScenePath = "Assets/Scenes/PhotoSessionScene.unity";
    private readonly IEventBus _bus;
    private readonly ISelectionService _selection;
    private readonly Clean_AssemblySystem _assembly;
    private readonly PartViewRegistry _parts;
    private readonly ElectricalWirePresentation _wires;
    private readonly INotificationService _notifications;
    private readonly bool _stored;
    private IDisposable _subscription;
    private bool _busy, _disposed;

    public PhotoSessionService(IEventBus bus, ISelectionService selection, Clean_AssemblySystem assembly,
        PartViewRegistry parts, ElectricalWirePresentation wires, INotificationService notifications, bool stored)
    { _bus = bus; _selection = selection; _assembly = assembly; _parts = parts; _wires = wires; _notifications = notifications; _stored = stored; }

    public void Initialize() => _subscription = _bus.Subscribe<OpenPhotoSessionRequest>(_ => Open());

    private async void Open()
    {
        if (_busy || _disposed) return;
        var selected = _selection.Current;
        if (!selected.HasValue || !_assembly.TryGetDroneForPart(selected.Value.PartId, out var drone))
        { _notifications.Warning("Сначала выберите дрон."); return; }
        if (!Application.CanStreamedLevelBeLoaded(ScenePath))
        { _notifications.Warning("Сцена фотосессии отсутствует в сборке."); return; }
        _busy = true;
        PhotoDroneVisual visual = null;
        try
        {
            if (!_stored) _assembly.Save();
            var renderers = new List<Renderer>();
            foreach (var id in drone.partInstanseIds)
                if (_parts.TryGet(id, out var part)) renderers.AddRange(part.GetComponentsInChildren<MeshRenderer>());
            renderers.AddRange(_wires.GetPhotoRenderers(drone.InstanceId));
            visual = PhotoDroneVisual.Create(renderers, _stored ? "Assets/Scenes/HangarScene.unity" : MenuNavigationService.ConstructorScenePath);
            await new LoadingSceneTransition().LoadAsync(ScenePath);
        }
        catch (Exception exception)
        {
            if (visual != null) UnityEngine.Object.Destroy(visual.gameObject);
            Debug.LogException(exception);
            if (!_disposed) _notifications.Warning("Не удалось открыть фотосессию.");
        }
        finally { _busy = false; }
    }

    public void Dispose() { _disposed = true; _subscription?.Dispose(); }
}
