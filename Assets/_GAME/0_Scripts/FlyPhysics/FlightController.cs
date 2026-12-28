using UnityEngine;
using Zenject;

public class FlightController : MonoBehaviour
{
    [SerializeField] private Rigidbody _rb;
    private DroneMixer _mixer;
    private FlightWinch _winch;
    private float _maximumThrust;

    [SerializeField]
    private DronePhysicsSimulation _simulation;

    [SerializeField] private DroneDebugInput _input;

    [Header("Rates")]
    [SerializeField] private float _maxPitchRate = 1.5f;
    [SerializeField] private float _maxRollRate = 1.5f;
    [SerializeField] private float _maxYawRate = 1f;
    [SerializeField, Range(1f, 80f)] private float _maxControlTilt = 35f;

    [Header("Stabilization")]
    [SerializeField] private float _pitchGain = 0.2f;
    [SerializeField] private float _rollGain = 0.2f;
    [SerializeField] private float _yawGain = 0.1f;

    [Header("PID")]
    [SerializeField]
    private PIDController _pitchPID;
    [SerializeField]
    private PIDController _rollPID;
    [SerializeField]
    private PIDController _yawPID;

    private bool _enabled = false;

    [Header("Max Corrections")]
    [SerializeField]
    private float _maxPitchCorrection = 0.2f;
    [SerializeField]
    private float _maxRollCorrection = 0.2f;
    [SerializeField]
    private float _maxYawCorrection = 0.1f;

    private void Awake()
    {
        _mixer = new();
    }

    public void Initialize(DroneDebugInput input, DronePhysicsSimulation simulation, Rigidbody rb )
    {
        _pitchPID.Reset();
        _rollPID.Reset();
        _yawPID.Reset();
        _enabled = true;
        _input = input;
        _simulation = simulation;
        _rb = rb;
        _winch = rb.GetComponent<FlightWinch>();
        _maximumThrust = 0f;
        foreach (var motor in simulation.Motors) _maximumThrust += motor.Data.MaxThrust;
    }


    private void FixedUpdate()
    {
        if (!_enabled) return;
        if (!_input.MotorsRunning)
        {
            _pitchPID.Reset();
            _rollPID.Reset();
            _yawPID.Reset();
            return;
        }

        FlightInput input = _input.CurrentInput;
        float payloadMass = _winch != null ? _winch.SuspendedMass : 0f;
        float verticalLift = Vector3.Dot(_rb.transform.up, Vector3.up);
        if (payloadMass > 0f && verticalLift > .5f && input.Throttle > 0f && _maximumThrust > 0f)
        {
            input.Throttle = Mathf.Clamp01(input.Throttle + payloadMass * Physics.gravity.magnitude /
                (_maximumThrust * verticalLift));
        }

        Vector3 localAngularVelocity =
            _rb.transform.InverseTransformDirection(_rb.angularVelocity);

        var rates = FlightControlRates.Calculate(_input.ControlMode, input, _rb.rotation,
            new Vector2(_maxPitchRate, _maxRollRate) * Mathf.Rad2Deg, _maxControlTilt) * Mathf.Deg2Rad;
        float desiredPitchRate = rates.x;
        float desiredRollRate = rates.y;

        float desiredYawRate =
            -input.Yaw * _maxYawRate;

        float pitchError =
            desiredPitchRate - localAngularVelocity.x;

        float rollError =
            desiredRollRate - localAngularVelocity.z;

        float yawError =
            desiredYawRate - localAngularVelocity.y;

        MixerInput mixerInput = new MixerInput
        {
            Throttle = input.Throttle,

            PitchCorrection = _pitchPID.Update( pitchError, Time.fixedDeltaTime),
            RollCorrection = _rollPID.Update(rollError, Time.fixedDeltaTime),
            YawCorrection = _yawPID.Update(yawError, Time.fixedDeltaTime),
            
        };

        mixerInput.PitchCorrection = Mathf.Clamp(
                        mixerInput.PitchCorrection,
                        -_maxPitchCorrection,
                        _maxPitchCorrection);

        mixerInput.RollCorrection = Mathf.Clamp(
                        mixerInput.RollCorrection,
                        -_maxRollCorrection,
                        _maxRollCorrection);

        mixerInput.YawCorrection = Mathf.Clamp(
                                        mixerInput.YawCorrection  ,
                                        -_maxYawCorrection,
                                        _maxYawCorrection);

        _mixer.Mix(_simulation.Motors,mixerInput);
    }
}
