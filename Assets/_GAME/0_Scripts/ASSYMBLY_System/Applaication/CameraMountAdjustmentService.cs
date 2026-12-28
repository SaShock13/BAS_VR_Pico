using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public sealed class CameraMountAdjustmentService : IInitializable, IDisposable
{
    public sealed class Session
    {
        public readonly PartDomainState Part;
        public readonly DronePartView View;
        public readonly CameraMountGeometry Geometry;
        internal Session(PartDomainState part, DronePartView view, CameraMountGeometry geometry)
        { Part = part; View = view; Geometry = geometry; }
    }

    private readonly Clean_AssemblySystem _assembly;
    private readonly PartViewRegistry _views;
    private readonly IEventBus _bus;
    private readonly Dictionary<string, Session> _pending = new();
    private IDisposable _setSubscription, _commitSubscription;

    public CameraMountAdjustmentService(Clean_AssemblySystem assembly, PartViewRegistry views, IEventBus bus)
    { _assembly = assembly; _views = views; _bus = bus; }

    public void Initialize()
    {
        _setSubscription = _bus.Subscribe<SetCameraMountAnglesRequest>(OnRequest);
        _commitSubscription = _bus.Subscribe<CommitCameraMountAdjustmentRequest>(r => Commit(r.InstanceId));
    }
    public void Dispose() { _setSubscription?.Dispose(); _commitSubscription?.Dispose(); _pending.Clear(); }

    public bool TryOpen(string id, out Session session)
    {
        session = null;
        if (string.IsNullOrEmpty(id) || !_assembly.TryGetPartDomainState(id, out var part) ||
            part.Type != PartType.CameraMount || !_views.TryGet(id, out var view) ||
            !view.TryGetComponent<CameraMountGeometry>(out var geometry) || geometry.UpperPivot == null) return false;
        session = new Session(part, view, geometry);
        return true;
    }

    public bool IsLive(Session session) => session != null && session.View != null && session.Geometry != null &&
        _views.TryGet(session.Part.InstanceId, out var view) && view == session.View &&
        _assembly.TryGetPartDomainState(session.Part.InstanceId, out var part) && ReferenceEquals(part, session.Part);

    // No EventBus traffic or hierarchy searches while the selected handle is being dragged.
    public bool Preview(Session session, Vector2 requested)
    {
        if (!IsLive(session) || !CameraMountRotation.IsFinite(requested) || session.View.IsGrabbed ||
            PartSpawnAnimator.IsAnimating(session.View.transform)) return false;
        var angles = CameraMountRotation.Clamp(requested);
        if ((angles - session.Part.CameraMountAngles).sqrMagnitude < .000001f) return false;
        session.Part.SetCameraMountAngles(angles);
        session.Geometry.ApplyAngles(angles);
        _pending[session.Part.InstanceId] = session;
        return true;
    }

    private void OnRequest(SetCameraMountAnglesRequest request)
    {
        if (TryOpen(request.InstanceId, out var session) && Preview(session, request.Angles)) Commit(request.InstanceId);
    }

    private void Commit(string id)
    {
        if (string.IsNullOrEmpty(id) || !_pending.TryGetValue(id, out var session)) return;
        _pending.Remove(id);
        if (!IsLive(session)) return;
        session.View.RefreshGeometryBounds();
        _bus.Publish(new CameraMountAnglesChangedEvent { InstanceId = id, Timestamp = DateTime.UtcNow });
        _bus.Publish(new AssemblyGeometryChangedEvent());
        _bus.Publish(new AssemblyChangedEvent { Timestamp = DateTime.UtcNow });
    }
}
