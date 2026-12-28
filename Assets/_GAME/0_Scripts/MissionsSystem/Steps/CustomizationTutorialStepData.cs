using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Mission System/Steps/Customization Tutorial")]
public sealed class CustomizationTutorialStepData : MissionStepData
{
    public enum Objective { CreateAndInstallBody, Length, NoseWidth, Rotation, Position, OpenMaterial, Material, Color, Smoothness, Metallic }
    public Objective Action;
    [TextArea(2, 5)] public string Description;

    public override MissionStep CreateStep(SceneMissionBinder binder) => new CustomizationTutorialStep(this, binder);

    public override string WithControllerNames(string description) => description;
}

public sealed class CustomizationTutorialStep : MissionStep
{
    private readonly CustomizationTutorialStepData _data;
    private readonly SceneMissionBinder _binder;
    private readonly List<IDisposable> _subscriptions = new();
    private readonly HashSet<string> _createdBodies = new();
    private BodyCustomizationState _body;
    private PartVisualProperties _visual;
    private bool _needsCheck;
    public override string Description => _data.Description;

    public CustomizationTutorialStep(CustomizationTutorialStepData data, SceneMissionBinder binder)
    { _data = data; _binder = binder; }

    public override void Enter()
    {
        var bus = _binder.EventBus;
        if (_data.Action == CustomizationTutorialStepData.Objective.CreateAndInstallBody)
        {
            Context.TutorialBodyId = null;
            _subscriptions.Add(bus.Subscribe<Clean_PartCreatedEvent>(e =>
            {
                if (_binder._AssemblySystem.TryGetPartDomainState(e.InstanceId, out var part) && part.Type == PartType.Body)
                    _createdBodies.Add(e.InstanceId);
                _needsCheck = true;
            }));
            _subscriptions.Add(bus.Subscribe<DronesRebuiltEvent>(_ => _needsCheck = true));
            _subscriptions.Add(bus.Subscribe<AssemblyChangedEvent>(_ => _needsCheck = true));
            return;
        }
        if (TryGetBody(out var body))
        {
            _body = body.BodyCustomization;
            if (_binder.PartViews != null && _binder.PartViews.TryGet(body.InstanceId, out var view))
                _body.Scale = PartSpawnAnimator.GetStableLocalScale(view.transform);
            _visual = body.VisualProperties;
        }
        _subscriptions.Add(bus.Subscribe<BodyCustomizationChangedEvent>(e =>
        {
            if (e.InstanceId == Context.TutorialBodyId) CheckBody();
        }));
        _subscriptions.Add(bus.Subscribe<PartVisualChangedEvent>(OnVisual));
        _subscriptions.Add(bus.Subscribe<PartMaterialPanelOpenedEvent>(e =>
        {
            if (_data.Action == CustomizationTutorialStepData.Objective.OpenMaterial &&
                e.InstanceId == Context.TutorialBodyId && TryGetBody(out _)) Complete();
        }));
    }

    public override void Tick()
    {
        if (!_needsCheck) return;
        _needsCheck = false;
        foreach (var id in _createdBodies)
        {
            if (!_binder._AssemblySystem.TryGetPartDomainState(id, out var body) ||
                body.LifecycleState != PartLifecycleState.Installed ||
                !_binder._AssemblySystem.TryGetDroneForPart(id, out _)) continue;
            Context.TutorialBodyId = id;
            Complete();
            break;
        }
    }

    private bool TryGetBody(out PartDomainState body)
    {
        body = null;
        return !string.IsNullOrEmpty(Context.TutorialBodyId) &&
            _binder._AssemblySystem.TryGetPartDomainState(Context.TutorialBodyId, out body) &&
            body.Type == PartType.Body && body.LifecycleState == PartLifecycleState.Installed &&
            _binder._AssemblySystem.TryGetDroneForPart(body.InstanceId, out _);
    }

    private void CheckBody()
    {
        if (!TryGetBody(out var body)) return;
        var state = body.BodyCustomization;
        bool changed = _data.Action switch
        {
            CustomizationTutorialStepData.Objective.Length => !Mathf.Approximately(state.Scale.z, _body.Scale.z),
            CustomizationTutorialStepData.Objective.NoseWidth => !Mathf.Approximately(state.NoseScale.x, _body.NoseScale.x),
            CustomizationTutorialStepData.Objective.Rotation => Quaternion.Angle(Quaternion.Euler(state.EulerAngles), Quaternion.Euler(_body.EulerAngles)) > .001f,
            CustomizationTutorialStepData.Objective.Position => state.Offset != _body.Offset,
            _ => false
        };
        if (changed) Complete();
    }

    private void OnVisual(PartVisualChangedEvent e)
    {
        if (e.InstanceId != Context.TutorialBodyId || !TryGetBody(out var body)) return;
        var visual = body.VisualProperties;
        bool changed = _data.Action switch
        {
            CustomizationTutorialStepData.Objective.Material => visual.MaterialId != _visual.MaterialId,
            CustomizationTutorialStepData.Objective.Color => visual.Color != _visual.Color,
            CustomizationTutorialStepData.Objective.Smoothness => !Mathf.Approximately(visual.Smoothness, _visual.Smoothness),
            CustomizationTutorialStepData.Objective.Metallic => !Mathf.Approximately(visual.Metallic, _visual.Metallic),
            _ => false
        };
        if (changed) Complete();
    }

    public override void Exit()
    {
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
        _createdBodies.Clear();
    }
}
