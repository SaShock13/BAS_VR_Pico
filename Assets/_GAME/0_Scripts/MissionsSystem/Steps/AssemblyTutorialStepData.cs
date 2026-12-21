using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Mission System/Steps/Assembly Tutorial")]
public sealed class AssemblyTutorialStepData : MissionStepData
{
    public enum Objective { GrabBottomPlate, Install, Validate }

    public Objective Action;
    public PartType PartType;
    [Min(1)] public int RequiredCount = 1;
    [TextArea(2, 5)] public string Description;

    public override MissionStep CreateStep(SceneMissionBinder binder) =>
        new AssemblyTutorialStep(this, binder);
}

public sealed class AssemblyTutorialStep : MissionStep
{
    private readonly AssemblyTutorialStepData _data;
    private readonly SceneMissionBinder _binder;
    private IDisposable _subscription;
    private IDisposable _grabSubscription;
    private bool _needsCheck;

    public override string Description => _data.Description;

    public AssemblyTutorialStep(AssemblyTutorialStepData data, SceneMissionBinder binder)
    {
        _data = data;
        _binder = binder;
    }

    public override void Enter()
    {
        _grabSubscription = _binder.EventBus.Subscribe<PartGrabStartedEvent>(OnPartGrabbed);
        switch (_data.Action)
        {
            case AssemblyTutorialStepData.Objective.Install:
                _subscription = _binder.EventBus.Subscribe<DronesRebuiltEvent>(_ => _needsCheck = true);
                _needsCheck = true;
                Tick();
                break;
            case AssemblyTutorialStepData.Objective.Validate:
                _subscription = _binder.EventBus.Subscribe<ManualDroneValidationPassedEvent>(OnValidationPassed);
                break;
        }

        if (!IsCompleted && _data.Action != AssemblyTutorialStepData.Objective.Validate)
            _binder._hintScenario.StartScenario(new HintContext(Description, null, _data.PartType));
    }

    public override void Tick()
    {
        if (!_needsCheck)
            return;
        _needsCheck = false;
        var assembly = _binder._AssemblySystem;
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
        _binder._hintScenario.StopScenario();
    }

    private void OnPartGrabbed(PartGrabStartedEvent grabbed)
    {
        var assembly = _binder._AssemblySystem;
        if (assembly.TryGetPartDomainState(Context.TutorialDroneId, out _) ||
            !assembly.TryGetPartDomainState(grabbed.InstanceId, out var part) ||
            part.Type != PartType.BottomPlate)
            return;

        Context.TutorialDroneId = grabbed.InstanceId;
        if (_data.Action == AssemblyTutorialStepData.Objective.GrabBottomPlate)
            Complete();
        else if (_data.Action == AssemblyTutorialStepData.Objective.Install)
            _needsCheck = true;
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
                    : requirement.Description) + " Затем повторите валидацию.", 6f));
            return;
        }
        Complete();
    }
}
