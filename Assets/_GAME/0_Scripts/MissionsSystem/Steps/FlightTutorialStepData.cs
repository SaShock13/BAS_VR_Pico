using UnityEngine;

[CreateAssetMenu(menuName = "Mission System/Steps/Flight Tutorial")]
public sealed class FlightTutorialStepData : MissionStepData
{
    public enum Objective { Message, StartMotors, Altitude, Descend, YawLeft, YawRight, Forward, Backward, Left, Right }
    public Objective Action;
    [TextArea(3, 10)] public string Description;
    [Min(0f)] public float MessageDuration = 8f;
    [Min(0f)] public float TargetAltitude = 5f;
    [Min(.1f)] public float Distance = 1f;
    [Min(1f)] public float TurnDegrees = 20f;

    public override MissionStep CreateStep(SceneMissionBinder binder) => new FlightTutorialStep(this, binder.FlightTutorial);
}

public sealed class FlightTutorialStep : MissionStep
{
    private readonly FlightTutorialStepData _data;
    private readonly FlightTutorialTelemetry _telemetry;
    private Vector3 _startPosition, _forward, _right;
    private float _startedAt, _nextCheck;
    public override string Description => _data.Description;

    public FlightTutorialStep(FlightTutorialStepData data, FlightTutorialTelemetry telemetry)
    { _data = data; _telemetry = telemetry; }

    public override void Enter()
    {
        _startedAt = Context.ElapsedMissionTime;
        _nextCheck = _startedAt;
        if (_telemetry?.Body == null) return;
        _startPosition = _telemetry.Body.position;
        _forward = Vector3.ProjectOnPlane(_telemetry.Body.rotation * Vector3.forward, Vector3.up).normalized;
        if (_forward.sqrMagnitude < .01f) _forward = Vector3.forward;
        _right = Vector3.Cross(Vector3.up, _forward);
    }

    public override void Tick()
    {
        if (Context.ElapsedMissionTime < _nextCheck) return;
        _nextCheck = Context.ElapsedMissionTime + .1f;
        if (_data.Action == FlightTutorialStepData.Objective.Message)
        {
            if (Context.ElapsedMissionTime - _startedAt >= _data.MessageDuration) Complete();
            return;
        }
        if (_telemetry?.Body == null || _telemetry.Input == null ||
            !_telemetry.Input.isActiveAndEnabled || !_telemetry.Input.MotorsRunning) return;

        var input = _telemetry.Input.CurrentInput;
        var displacement = _telemetry.Body.position - _startPosition;
        var heading = Vector3.ProjectOnPlane(_telemetry.Body.rotation * Vector3.forward, Vector3.up);
        float turn = Vector3.SignedAngle(_forward, heading, Vector3.up);
        bool reached = _data.Action switch
        {
            FlightTutorialStepData.Objective.StartMotors => true,
            FlightTutorialStepData.Objective.Altitude => _telemetry.Body.position.y - _telemetry.LaunchHeight >= _data.TargetAltitude,
            FlightTutorialStepData.Objective.Descend => _telemetry.Input.Vertical < -.25f && -displacement.y >= _data.Distance,
            FlightTutorialStepData.Objective.YawLeft => input.Yaw > .25f && turn <= -_data.TurnDegrees,
            FlightTutorialStepData.Objective.YawRight => input.Yaw < -.25f && turn >= _data.TurnDegrees,
            FlightTutorialStepData.Objective.Forward => input.Pitch > .25f && Vector3.Dot(displacement, _forward) >= _data.Distance,
            FlightTutorialStepData.Objective.Backward => input.Pitch < -.25f && Vector3.Dot(displacement, _forward) <= -_data.Distance,
            FlightTutorialStepData.Objective.Left => input.Roll < -.25f && Vector3.Dot(displacement, _right) <= -_data.Distance,
            FlightTutorialStepData.Objective.Right => input.Roll > .25f && Vector3.Dot(displacement, _right) >= _data.Distance,
            _ => false
        };
        if (reached) Complete();
    }
}
