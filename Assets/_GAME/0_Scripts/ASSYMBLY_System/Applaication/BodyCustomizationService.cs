using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public sealed class BodyCustomizationService : IInitializable, IDisposable
{
    public sealed class Session
    {
        public readonly PartDomainState Part;
        public readonly DronePartView View;
        public readonly CustomizableBody Body;
        public BodyCustomizationState Current;
        internal Session(PartDomainState part, DronePartView view, CustomizableBody body)
        {
            Part = part; View = view; Body = body;
            Current = part.HasBodyCustomization ? part.BodyCustomization : BodyCustomizationState.Default;
            Current.Scale = PartSpawnAnimator.GetStableLocalScale(view.transform);
        }
    }

    private readonly Clean_AssemblySystem _assembly;
    private readonly PartViewRegistry _views;
    private readonly IEventBus _bus;
    private readonly Dictionary<string, Session> _pending = new();
    private IDisposable _setSubscription, _commitSubscription;

    public BodyCustomizationService(Clean_AssemblySystem assembly, PartViewRegistry views, IEventBus bus)
    { _assembly = assembly; _views = views; _bus = bus; }

    public void Initialize()
    {
        _setSubscription = _bus.Subscribe<SetBodyCustomizationRequest>(OnRequest);
        _commitSubscription = _bus.Subscribe<CommitBodyCustomizationRequest>(r => Commit(r.InstanceId));
    }
    public void Dispose() { _setSubscription?.Dispose(); _commitSubscription?.Dispose(); _pending.Clear(); }

    public bool TryOpen(string id, out Session session)
    {
        session = null;
        if (string.IsNullOrEmpty(id) || !_assembly.TryGetPartDomainState(id, out var part) || part.Type != PartType.Body ||
            !_views.TryGet(id, out var view) || !view.TryGetComponent<CustomizableBody>(out var body)) return false;
        session = new Session(part, view, body);
        return true;
    }

    private bool IsLive(Session session) => session != null && session.View != null &&
        _views.TryGet(session.Part.InstanceId, out var view) && view == session.View &&
        _assembly.TryGetPartDomainState(session.Part.InstanceId, out var part) && ReferenceEquals(part, session.Part);

    // Continuous previews avoid EventBus allocation/logging; only the release records a snapshot.
    public bool Preview(Session session, BodyCustomizationState requested)
    {
        if (!IsLive(session) || session.View.IsGrabbed || PartSpawnAnimator.IsAnimating(session.View.transform) || !requested.IsFinite) return false;
        var state = requested.Clamped();
        var previous = session.Current;
        if (state.Same(previous)) return false;
        var t = session.View.transform;
        t.localPosition += state.Offset - previous.Offset;
        t.localRotation = t.localRotation * Quaternion.Inverse(Quaternion.Euler(previous.EulerAngles)) * Quaternion.Euler(state.EulerAngles);
        t.localScale = state.Scale;
        session.View.RefreshScaleIndependentMounts();
        session.Body.ApplyShape(state);
        session.Current = state;
        session.Part.SetBodyCustomization(state);
        _pending[session.Part.InstanceId] = session;
        return true;
    }

    private void OnRequest(SetBodyCustomizationRequest request)
    {
        if (TryOpen(request.InstanceId, out var session) && Preview(session, request.State)) Commit(request.InstanceId);
    }

    private void Commit(string id)
    {
        if (string.IsNullOrEmpty(id) || !_pending.TryGetValue(id, out var session)) return;
        _pending.Remove(id);
        if (!IsLive(session)) return;
        session.Body.CommitGeometry();
        _bus.Publish(new BodyCustomizationChangedEvent { InstanceId = id, Timestamp = DateTime.UtcNow });
        _bus.Publish(new AssemblyGeometryChangedEvent());
        _bus.Publish(new AssemblyChangedEvent { Timestamp = DateTime.UtcNow });
    }
}
