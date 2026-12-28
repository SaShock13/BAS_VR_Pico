using UnityEngine;

public class PickUpCargoStep : MissionStep
{
    private readonly Cargo _cargo;
    public override Transform Target { get; }

    public PickUpCargoStep() { }

    public PickUpCargoStep(Cargo cargo, Transform target)
    {
        _cargo = cargo;
        Target = target;
    }

    public override void Tick()
    {
        // A load caught before this objective becomes active also counts as picked up.
        if (_cargo != null && _cargo.IsAttached) Complete();
    }

    public override string Description => "Зацепите груз лебёдкой или жёстким захватом. Начните подъём плавно.";

    public override void Enter()
    {
        base.Enter();
        MissionEvents.CargoPickedUp += OnCargoPickedUp;
    }

    public override void Exit()
    {
        base.Exit();
        MissionEvents.CargoPickedUp -= OnCargoPickedUp;
    }

    private void OnCargoPickedUp()
    {
        if (_cargo == null || _cargo.IsAttached) Complete();
    }
}
