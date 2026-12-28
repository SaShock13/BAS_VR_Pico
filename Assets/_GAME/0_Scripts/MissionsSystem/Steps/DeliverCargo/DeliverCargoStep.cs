using UnityEngine;

public class DeliverCargoStep : MissionStep
{
    private readonly Cargo _cargo;
    public override Transform Target { get; }

    public DeliverCargoStep() { }

    public DeliverCargoStep(Cargo cargo, Transform target)
    {
        _cargo = cargo;
        Target = target;
    }

    public override void Tick()
    {
        if (_cargo != null && Target != null && !_cargo.IsAttached && _cargo.WasPickedUp &&
            (_cargo.transform.position - Target.position).sqrMagnitude <= 2.25f &&
            _cargo.HasSupport && _cargo.Body != null && _cargo.Body.linearVelocity.sqrMagnitude < 0.25f)
            _cargo.Deliver();
    }

    public override string Description => "Deliver Cargo";

    public override void Enter()
    {
        base.Enter();
        MissionEvents.CargoDelivered += OnCargoDelivered;
    }

    public override void Exit()
    {
        base.Exit();
        MissionEvents.CargoDelivered -= OnCargoDelivered;
    }

    private void OnCargoDelivered()
    {
        if (_cargo == null || _cargo.IsDelivered) Complete();
    }
}
