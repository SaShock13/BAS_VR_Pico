using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public sealed class VFXService : IVFXService, IInitializable, IDisposable
{
    // The effect prefabs were authored at metre scale; drone parts are typically 7–22 cm.
    private const float DeletedScale = 0.09f;
    private const float AttachedScale = 0.18f;
    // The stretched glow in the duplicate prefab spans about 3.6 m at unit scale.
    private const float DuplicatePrefabHeight = 3.64f;
    private const float DuplicateScaleMultiplier = 4f;
    private readonly IVFXPlayer _player;
    private readonly IEventBus _eventBus;
    private readonly List<IDisposable> _subscriptions = new List<IDisposable>();

    public VFXService(IVFXPlayer player, IEventBus eventBus)
    {
        _player = player;
        _eventBus = eventBus;
    }

    public void Initialize()
    {
        if (_subscriptions.Count != 0) return;
        _subscriptions.Add(_eventBus.Subscribe<PlayVFXRequest>(e => PlayVFX(e.VFXId, e.Position, e.Scale)));
        _subscriptions.Add(_eventBus.Subscribe<PartSocketAttachedEvent>(e => PlayVFX(VFXId.PartAttached, e.Position, Vector3.one * AttachedScale)));
        _subscriptions.Add(_eventBus.Subscribe<PartFreeAttachedEvent>(e => PlayVFX(VFXId.PartAttached, e.Position, Vector3.one * AttachedScale)));
        _subscriptions.Add(_eventBus.Subscribe<PartSocketDetachedEvent>(e => PlayVFX(VFXId.PartDetached, e.Position, Vector3.one * AttachedScale)));
        _subscriptions.Add(_eventBus.Subscribe<Clean_PartDeletedEvent>(e => PlayVFX(VFXId.PartDeleted, e.Position,
            Vector3.one * DeletedScale * (e.VisualSize > 0f ? Mathf.Clamp(e.VisualSize / 0.15f, 0.2f, 5f) : 1f)), filter: e => !e.AnimatedTransfer));
        _subscriptions.Add(_eventBus.Subscribe<PartDublicatedEvent>(OnPartDublicated));
    }

    private void OnPartDublicated(PartDublicatedEvent e)
    {
        float height = e.LiftHeight * DuplicateScaleMultiplier;
        float scale = height / DuplicatePrefabHeight;
        var position = e.EffectBasePosition is Vector3 basePosition
            ? basePosition
            : e.Position;
        PlayVFX(VFXId.PartDublicated, position, Vector3.one * scale);
    }

    public void PlayVFX(VFXId id, Vector3 position, Vector3 scale) => _player.Play(id, position, scale);

    public void Dispose()
    {
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
    }
}
