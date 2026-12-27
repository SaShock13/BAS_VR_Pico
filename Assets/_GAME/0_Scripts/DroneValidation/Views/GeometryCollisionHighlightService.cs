using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public sealed class GeometryCollisionHighlightService : IInitializable, IDisposable
{
    private sealed class Pair
    {
        public string DroneId, FirstId, SecondId, FirstParent, SecondParent;
    }

    private readonly Clean_AssemblySystem _assembly;
    private readonly IEventBus _bus;
    private readonly List<Pair> _pairs = new();
    private readonly HashSet<DronePartView> _highlighted = new();
    private readonly HashSet<DronePartView> _desired = new();
    private readonly List<IDisposable> _subscriptions = new();
    private GeometryCollisionBlink _blink;

    public GeometryCollisionHighlightService(Clean_AssemblySystem assembly, IEventBus bus)
    {
        _assembly = assembly;
        _bus = bus;
    }

    public void Initialize()
    {
        _subscriptions.Add(_bus.Subscribe<DronesRebuiltEvent>(_ => Prune()));
        _subscriptions.Add(_bus.Subscribe<AssemblyGeometryChangedEvent>(_ => Prune()));
        _subscriptions.Add(_bus.Subscribe<Clean_PartDeletedEvent>(_ => Prune()));
        DroneValidationSettings.Changed += OnSettingsChanged;
    }

    public void Clear(string droneId)
    {
        _pairs.RemoveAll(pair => pair.DroneId == droneId);
        Refresh();
    }

    public void Show(string droneId, DroneReadinessResult result)
    {
        _pairs.RemoveAll(pair => pair.DroneId == droneId);
        foreach (var group in result.Groups)
        foreach (var collision in group.GeometryCollisions)
        {
            var first = _assembly.GetPartDomainState(collision.FirstId);
            var second = _assembly.GetPartDomainState(collision.SecondId);
            _pairs.Add(new Pair
            {
                DroneId = droneId, FirstId = collision.FirstId, SecondId = collision.SecondId,
                FirstParent = first.AttachedPartInstanceId, SecondParent = second.AttachedPartInstanceId
            });
        }
        Refresh();
    }

    private bool StillAttached(string partId, string parentId, string droneId)
    {
        return _assembly.TryGetPartDomainState(partId, out var part) &&
            part.AttachedPartInstanceId == parentId &&
            _assembly.TryGetDroneForPart(partId, out var drone) && drone.InstanceId == droneId;
    }

    private void Prune()
    {
        _pairs.RemoveAll(pair => !StillAttached(pair.FirstId, pair.FirstParent, pair.DroneId) ||
            !StillAttached(pair.SecondId, pair.SecondParent, pair.DroneId));
        Refresh();
    }

    private void Refresh()
    {
        _desired.Clear();
        foreach (var pair in _pairs)
        {
            var first = _assembly.GetViewById(pair.FirstId);
            var second = _assembly.GetViewById(pair.SecondId);
            if (first != null) _desired.Add(first);
            if (second != null) _desired.Add(second);
        }

        foreach (var view in _highlighted)
            if (view != null && !_desired.Contains(view)) view.SetGeometryErrorPulse(false);
        _highlighted.Clear();
        foreach (var view in _desired) _highlighted.Add(view);

        if (_highlighted.Count == 0)
        {
            if (_blink != null)
            {
                _blink.StopAllCoroutines();
                UnityEngine.Object.Destroy(_blink.gameObject);
            }
            _blink = null;
            return;
        }
        if (_blink == null)
        {
            var host = new GameObject("Geometry error highlights");
            _blink = host.AddComponent<GeometryCollisionBlink>();
            _blink.Begin(Pulse);
        }
        Pulse(true);
    }

    private void Pulse(bool visible)
    {
        foreach (var view in _highlighted)
            if (view != null) view.SetGeometryErrorPulse(visible);
    }

    private void OnSettingsChanged()
    {
        if (DroneValidationSettings.GeometryValidation) return;
        _pairs.Clear();
        Refresh();
    }

    public void Dispose()
    {
        DroneValidationSettings.Changed -= OnSettingsChanged;
        foreach (var subscription in _subscriptions) subscription.Dispose();
        Pulse(false);
        _highlighted.Clear();
        _pairs.Clear();
        if (_blink != null)
        {
            _blink.StopAllCoroutines();
            UnityEngine.Object.Destroy(_blink.gameObject);
        }
    }
}
