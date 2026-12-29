using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Mission System/Steps/Assembly Tutorial")]
public sealed class AssemblyTutorialStepData : MissionStepData
{
    public enum Objective { GrabBottomPlate, Install, Validate, InspectInstalledPart, DetachSelectedPart, ReinstallSelectedPart, CreateBottomPlate, ValidateMissingPropeller }

    public Objective Action;
    public PartType PartType;
    [Min(1)] public int RequiredCount = 1;
    [TextArea(2, 5)] public string Description;

    public override MissionStep CreateStep(SceneMissionBinder binder) =>
        new AssemblyTutorialStep(this, binder);

    // Buttons are explained inline when a new interaction is introduced.
    // Keep visual button hints without repeating their glossary after every step.
    public override string WithControllerNames(string description) => description;
}

public sealed class AssemblyTutorialStep : MissionStep
{
    private readonly AssemblyTutorialStepData _data;
    private readonly SceneMissionBinder _binder;
    private IDisposable _subscription;
    private IDisposable _grabSubscription;
    private bool _needsCheck;
    private bool _detachRequested;

    public override string Description => _data.Description;

    public AssemblyTutorialStep(AssemblyTutorialStepData data, SceneMissionBinder binder)
    {
        _data = data;
        _binder = binder;
    }

    public override void Enter()
    {
        if (_data.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate ||
            _data.Action == AssemblyTutorialStepData.Objective.Install)
            _grabSubscription = _binder.EventBus.Subscribe<PartGrabStartedEvent>(OnPartGrabbed);
        switch (_data.Action)
        {
            case AssemblyTutorialStepData.Objective.CreateBottomPlate:
                Context.TutorialDroneId = null;
                _subscription = _binder.EventBus.Subscribe<Clean_PartCreatedEvent>(e =>
                {
                    if (IsCompleted || !_binder._AssemblySystem.TryGetPartDomainState(e.InstanceId, out var created) ||
                        created.Type != PartType.BottomPlate) return;
                    Context.TutorialDroneId = created.InstanceId;
                    Complete();
                });
                break;
            case AssemblyTutorialStepData.Objective.Install:
                _subscription = _binder.EventBus.Subscribe<DronesRebuiltEvent>(_ => _needsCheck = true);
                _needsCheck = true;
                Tick();
                break;
            case AssemblyTutorialStepData.Objective.Validate:
                _subscription = _binder.EventBus.Subscribe<ManualDroneValidationPassedEvent>(OnValidationPassed);
                break;
            case AssemblyTutorialStepData.Objective.ValidateMissingPropeller:
                _subscription = _binder.EventBus.Subscribe<ManualDroneValidationFailedEvent>(e =>
                {
                    if (e.DroneId == Context.TutorialDroneId && !HasRequiredParts(_data))
                        Complete();
                });
                break;
            case AssemblyTutorialStepData.Objective.InspectInstalledPart:
                Context.TutorialDisassemblyPartId = null;
                _binder.Selection.Changed += OnPartSelected;
                break;
            case AssemblyTutorialStepData.Objective.DetachSelectedPart:
                _subscription = _binder.EventBus.Subscribe<PartSocketDetachRequest>(e =>
                {
                    if (e.PartInstanceId != Context.TutorialDisassemblyPartId) return;
                    _detachRequested = true;
                    _needsCheck = true;
                });
                break;
            case AssemblyTutorialStepData.Objective.ReinstallSelectedPart:
                _subscription = _binder.EventBus.Subscribe<DronesRebuiltEvent>(_ => _needsCheck = true);
                _needsCheck = true;
                break;
        }

        if (!IsCompleted && (_data.Action == AssemblyTutorialStepData.Objective.CreateBottomPlate ||
                             _data.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate ||
                             _data.Action == AssemblyTutorialStepData.Objective.Install))
            _binder._hintScenario.StartScenario(new HintContext(Description, null, _data.PartType));
    }

    public override void Tick()
    {
        if (!_needsCheck)
            return;
        _needsCheck = false;
        var assembly = _binder._AssemblySystem;
        if (_data.Action == AssemblyTutorialStepData.Objective.DetachSelectedPart)
        {
            if (_detachRequested && assembly.TryGetPartDomainState(Context.TutorialDisassemblyPartId, out var detached) &&
                detached.LifecycleState != PartLifecycleState.Installed &&
                !assembly.TryGetDroneForPart(detached.InstanceId, out _))
                Complete();
            return;
        }
        if (_data.Action == AssemblyTutorialStepData.Objective.ReinstallSelectedPart)
        {
            if (IsInstalledOnTutorialDrone(Context.TutorialDisassemblyPartId, out var restored) &&
                restored.AttachedSocketId == Context.TutorialDisassemblySocketId &&
                restored.AttachedPartInstanceId == Context.TutorialDisassemblyParentId)
                Complete();
            return;
        }
        if (HasRequiredParts(_data) ||
            (_data.PartType == PartType.RadioAntenna &&
             assembly.TryGetDroneForPart(Context.TutorialDroneId, out _) &&
             assembly.HasPartAttachedToFreePart(PartType.RadioAntenna, PartType.TopPlate)))
            Complete();
    }

    public override void Exit()
    {
        _subscription?.Dispose();
        _grabSubscription?.Dispose();
        if (_data.Action == AssemblyTutorialStepData.Objective.InspectInstalledPart)
            _binder.Selection.Changed -= OnPartSelected;
        _binder._hintScenario.StopScenario();
    }

    private bool IsInstalledOnTutorialDrone(string id, out PartDomainState part)
    {
        part = null;
        return !string.IsNullOrEmpty(id) && _binder._AssemblySystem.TryGetPartDomainState(id, out part) &&
            part.LifecycleState == PartLifecycleState.Installed &&
            _binder._AssemblySystem.TryGetDroneForPart(id, out var drone) &&
            drone.InstanceId == Context.TutorialDroneId;
    }

    private void OnPartSelected(SelectionTarget? target)
    {
        if (IsCompleted || !target.HasValue || !IsInstalledOnTutorialDrone(target.Value.PartId, out var part) ||
            part.Type != _data.PartType) return;
        Context.TutorialDisassemblyPartId = part.InstanceId;
        Context.TutorialDisassemblySocketId = part.AttachedSocketId;
        Context.TutorialDisassemblyParentId = part.AttachedPartInstanceId;
        Complete();
    }

    private void OnPartGrabbed(PartGrabStartedEvent grabbed)
    {
        var assembly = _binder._AssemblySystem;
        if (!assembly.TryGetPartDomainState(grabbed.InstanceId, out var part) ||
            part.Type != PartType.BottomPlate)
            return;

        if (_data.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate)
        {
            if (assembly.TryGetPartDomainState(Context.TutorialDroneId, out _) &&
                Context.TutorialDroneId != grabbed.InstanceId) return;
            Context.TutorialDroneId = grabbed.InstanceId;
            Complete();
        }
        else if (_data.Action == AssemblyTutorialStepData.Objective.Install &&
                 !assembly.TryGetPartDomainState(Context.TutorialDroneId, out _))
        {
            Context.TutorialDroneId = grabbed.InstanceId;
            _needsCheck = true;
        }
    }

    private bool HasRequiredParts(AssemblyTutorialStepData requirement)
    {
        var assembly = _binder._AssemblySystem;
        if (!assembly.TryGetDroneForPart(Context.TutorialDroneId, out var drone))
            return false;

        int installed = 0;
        foreach (var id in drone.partInstanseIds)
        {
            if (!assembly.TryGetPartDomainState(id, out var part) ||
                part.LifecycleState != PartLifecycleState.Installed || part.Type != requirement.PartType)
                continue;
            if (part.Type == PartType.Esc && _binder.PartConfigs.Get(part.PartId).EscMotorChannels != 4)
                continue;
            if (++installed >= requirement.RequiredCount)
                return true;
        }
        return false;
    }

    private void OnValidationPassed(ManualDroneValidationPassedEvent validation)
    {
        if (validation.DroneId != Context.TutorialDroneId)
            return;

        foreach (var step in Context.Definition.Steps)
        {
            if (step is not AssemblyTutorialStepData requirement ||
                requirement.Action != AssemblyTutorialStepData.Objective.Install ||
                HasRequiredParts(requirement))
                continue;
            _binder.EventBus.Publish(new MissionBriefingEvent(
                (requirement.PartType == PartType.RadioAntenna
                    ? "Установите антенну приёмника на верхнюю пластину учебного дрона."
                    : requirement.Description) + " Затем повторите валидацию.", 6f, Context.NotificationLifetime));
            return;
        }
        Complete();
    }
}
