using UnityEngine;

public class FlyToPointStep : MissionStep
{
    private readonly Transform _target;
    private readonly float _radius;
    private readonly bool _requireGateCrossing;
    private readonly Cargo _requiredCargo;
    private Vector3 _previousPosition;
    public override string Description => _requiredCargo != null
        ? $"Пронесите груз через {_target.name}. Не задевайте стены; потеряли груз — подберите его снова."
        : $"Fly To {_target.name}";

    public override Transform Target => _target;


    public FlyToPointStep(
        Transform target,
        float radius,
        bool requireGateCrossing = false, Cargo requiredCargo = null)
    {
        _target = target;
        _radius = radius;
        _requireGateCrossing = requireGateCrossing;
        _requiredCargo = requiredCargo;
    }

    public override void Enter()
    {
        if (_requireGateCrossing)
            _previousPosition = _target.InverseTransformPoint(Context.Player.position);
    }

    public override void Tick()
    {
        if (_requireGateCrossing)
        {
            var current = _target.InverseTransformPoint(Context.Player.position);
            var previous = _previousPosition;
            _previousPosition = current;
            if (_requiredCargo != null && (!_requiredCargo.IsAttached || _requiredCargo.IsBroken)) return;
            if (previous.z < 0f && current.z >= 0f)
            {
                var crossing = Vector3.Lerp(previous, current, -previous.z / (current.z - previous.z));
                if (crossing.x * crossing.x + crossing.y * crossing.y <= _radius * _radius)
                    Complete();
            }
            return;
        }

        if (_requiredCargo != null && (!_requiredCargo.IsAttached || _requiredCargo.IsBroken ||
            (_requiredCargo.transform.position - _target.position).sqrMagnitude > _radius * _radius)) return;
        float distance = Vector3.Distance(
            Context.Player.position,
            _target.position);

        if (distance <= _radius)
        {
            Complete();
        }
    }
}
