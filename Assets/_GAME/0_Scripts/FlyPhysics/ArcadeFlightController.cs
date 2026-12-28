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
    private FlightWinch _winch;
    private bool _holdingPayloadHeight;
    private float _payloadHeight;
    internal float LastThrust { get; private set; }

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
        _winch = body.GetComponent<FlightWinch>();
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
            _holdingPayloadHeight = false;
            if (_motorsWereRunning)
            {
                LastThrust = 0f;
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
        float gravity = Physics.gravity.magnitude;
        float payloadMass = _winch != null ? _winch.SuspendedMass : 0f;
        float massRatio = 1f + payloadMass / Mathf.Max(.001f, _body.mass);
        float hoverThrust = gravity * massRatio;
        float climbAcceleration = settings.VerticalAcceleration;
        float stick = _input.Vertical;
        float thrust = hoverThrust + stick * (stick < 0f ? hoverThrust : climbAcceleration * massRatio);
        float verticalLift = Vector3.Dot(attitude * Vector3.up, Vector3.up);
        bool uprightAssistance = payloadMass > 0f && verticalLift > .5f;
        if (uprightAssistance && Mathf.Abs(stick) < .05f)
        {
            if (!_holdingPayloadHeight) _payloadHeight = _body.position.y;
            _holdingPayloadHeight = true;
            // Arrest deployment/pickup transients and return to the neutral-stick height.
            float correction = Mathf.Clamp((_payloadHeight - _body.position.y) * 4f - _body.linearVelocity.y * 3f,
                -gravity * .5f, climbAcceleration);
            thrust = Mathf.Max(0f, thrust + correction * massRatio);
        }
        else _holdingPayloadHeight = false;
        // A tilted rotor axis must still provide the required vertical force.
        if (uprightAssistance) thrust /= verticalLift;
        LastThrust = thrust;
        _body.AddForce(attitude * Vector3.up * thrust, ForceMode.Acceleration);
        UpdateBattery(thrust, gravity, gravity + climbAcceleration, dt);
    }

    private void UpdateBattery(float thrust, float hoverThrust, float maxThrust, float deltaTime)
    {
        if (_physics?.Battery == null || hoverThrust <= 0f) return;
        // Keep the build's hover load where possible and reserve headroom for the full arcade climb range.
        float hoverLoad = Mathf.Min(_physics.HoverThrottle, 1f / RelativePower(maxThrust / hoverThrust));
        float target = Mathf.Clamp01(hoverLoad * RelativePower(thrust / hoverThrust));
        float current = 0f;
        for (int i = 0; i < _motorThrottles.Length; i++)
        {
            var motor = _physics.Motors[i];
            _motorThrottles[i] = Mathf.Lerp(_motorThrottles[i], target, motor.ResponseSpeed * deltaTime);
            current += BatteryDischarge.MotorCurrent(motor, _motorThrottles[i]);
        }
        BatteryDischarge.Step(_physics.Battery, current, deltaTime);
    }

    private static float RelativePower(float thrustRatio) => thrustRatio * Mathf.Sqrt(thrustRatio);
}
