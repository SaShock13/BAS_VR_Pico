using UnityEngine;

public class DeliverCargoStep : MissionStep
{
    private readonly Cargo _cargo;
    private float _settledTime;
    public override Transform Target { get; }

    public DeliverCargoStep() { }

    public DeliverCargoStep(Cargo cargo, Transform target)
    {
        _cargo = cargo;
        Target = target;
    }

    public override void Tick()
    {
        if (_cargo != null && Target != null && !_cargo.IsBroken && !_cargo.IsAttached && _cargo.WasPickedUp &&
            (_cargo.transform.position - Target.position).sqrMagnitude <= .36f &&
            (_cargo.LastReleasePosition - Target.position).sqrMagnitude <= .64f &&
            _cargo.LastReleasePosition.y - Target.position.y >= .20f &&
            _cargo.LastReleasePosition.y - Target.position.y <= .45f &&
            _cargo.HasSupport && _cargo.Body != null && _cargo.Body.linearVelocity.sqrMagnitude < 0.25f)
        {
            _settledTime += Time.deltaTime;
            if (_settledTime >= .6f) _cargo.Deliver();
        }
        else _settledTime = 0f;
    }

    public override string Description => "Зависните над центром площадки. Остановите снижение и отпустите груз с высоты 10–35 см над площадкой. Дождитесь его остановки. Если отпустили неверно — подберите и повторите.";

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
