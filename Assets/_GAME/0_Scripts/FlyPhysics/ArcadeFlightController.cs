using UnityEngine;

// A single body, direct movement and held attitude; no motor mixer or PID.
public sealed class ArcadeFlightController : MonoBehaviour
{
    [SerializeField] private ArcadeFlightSettings settings;
    private Rigidbody _body;
    private DroneDebugInput _input;
    private DronePhysicsData _physics;
    private float[] _motorThrottles;
    private bool _motorsWereRunning;

    public void Initialize(Rigidbody body, DroneDebugInput input, ArcadeFlightSettings flightSettings, DronePhysicsData physics)
    {
        if (flightSettings == null)
        {
            Debug.LogError("Assign ArcadeFlightSettings on FlightSceneBootsttrap before launching arcade flight.", this);
            enabled = false;
            return;
        }
        settings = flightSettings;
        _body = body;
        _input = input;
        _physics = physics;
        _motorThrottles = new float[physics.Motors.Count];
        body.isKinematic = false;
        body.useGravity = true;
        body.centerOfMass = Vector3.zero;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        body.linearDamping = settings.Drag;
        body.angularVelocity = Vector3.zero;
    }

    private void FixedUpdate()
    {
        if (_body == null || _input == null || settings == null) return;
        // Read the shared asset each physics step so Inspector edits apply during flight.
        float maxTilt = settings.MaxTilt;
        float tiltSpeed = settings.TiltSpeed;
        float drag = settings.Drag;
        if (_body.linearDamping != drag) _body.linearDamping = drag;
        if (!_input.isActiveAndEnabled || !_input.MotorsRunning)
        {
            if (_motorsWereRunning)
            {
                if (_physics?.Battery != null) _physics.Battery.CurrentDraw = 0f;
                System.Array.Clear(_motorThrottles, 0, _motorThrottles.Length);
                _motorsWereRunning = false;
            }
            return;
        }
        _motorsWereRunning = true;
        var input = _input.CurrentInput;
        float dt = Time.fixedDeltaTime;
        var rates = FlightControlRates.Calculate(_input.ControlMode, input, _body.rotation,
            Vector2.one * tiltSpeed, maxTilt);
        var attitude = _body.rotation * Quaternion.Euler(
            rates.x * dt, -input.Yaw * settings.YawSpeed * dt, rates.y * dt);
        _body.MoveRotation(attitude);
        float hoverThrust = Physics.gravity.magnitude;
        float stick = _input.Vertical;
        float thrust = hoverThrust + stick * (stick < 0f ? hoverThrust : settings.VerticalAcceleration);
        UpdateBattery(thrust, hoverThrust, dt);
        if (!enabled) return;
        _body.AddForce(attitude * Vector3.up * thrust, ForceMode.Acceleration);
    }

    private void UpdateBattery(float thrust, float gravity, float deltaTime)
    {
        if (_physics?.Battery == null || gravity <= 0f) return;
        float target = Mathf.Clamp01(_physics.HoverThrottle * thrust / gravity);
        float current = 0f;
        for (int i = 0; i < _motorThrottles.Length; i++)
        {
            var motor = _physics.Motors[i];
            _motorThrottles[i] = Mathf.Lerp(_motorThrottles[i], target, motor.ResponseSpeed * deltaTime);
            current += BatteryDischarge.MotorCurrent(motor, _motorThrottles[i]);
        }
        BatteryDischarge.Step(_physics.Battery, current, deltaTime);
    }
}
