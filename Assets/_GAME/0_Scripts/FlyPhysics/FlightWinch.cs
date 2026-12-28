using UnityEngine;
using UnityEngine.SceneManagement;

// Three short constrained segments: bounded physics cost for a 20 cm cable.
public sealed class FlightWinch : MonoBehaviour
{
    private const int SegmentCount = 3;
    private const float MaximumLength = 0.20f;
    private const float MinimumLength = 0.018f;
    private const float CableSpeed = 0.10f;
    private const float SegmentMass = 0.015f;
    private const float HookRadius = 0.015f;
    private readonly Rigidbody[] _segments = new Rigidbody[SegmentCount];
    private readonly ConfigurableJoint[] _joints = new ConfigurableJoint[SegmentCount];
    private readonly Vector3[] _points = new Vector3[SegmentCount + 1];
    private Rigidbody _drone;
    private WinchMount _mount;
    private LineRenderer _line;
    private GameObject _cable;
    private Cargo _cargo;
    private ConfigurableJoint _grip;
    private Cargo _captureTarget;
    private Vector3 _exitAnchor, _previousHookPosition, _captureDirection;
    private float _length = MinimumLength;
    private enum CableState { Stowed, Extending, Hanging, Attached, Retracting }
    private CableState _state;
    private bool IsRigidCapture => _mount != null && _mount.RigidCapture;
    public bool CanCapture => !IsRigidCapture && (_state == CableState.Extending || _state == CableState.Hanging);
    public float SuspendedMass => isActiveAndEnabled && _state != CableState.Stowed
        ? (IsRigidCapture ? 0f : SegmentCount * SegmentMass) +
            (_cargo != null && _cargo.IsAttached && _cargo.Body != null ? _cargo.Body.mass : 0f)
        : 0f;
    private Vector3 Exit => _mount.transform.TransformPoint(_mount.CableExit);
    private Vector3 PhysicsExit => _drone.position + _drone.rotation * Vector3.Scale(_exitAnchor, _drone.transform.lossyScale);

    public void Initialize(Rigidbody drone, WinchMount mount, Cargo captureTarget = null)
    {
        _drone = drone;
        _mount = mount;
        _captureTarget = captureTarget;
        _exitAnchor = drone.transform.InverseTransformPoint(Exit);
        _captureDirection = drone.transform.InverseTransformDirection(-mount.transform.up);
        if (IsRigidCapture) return;
        _cable = new GameObject("Winch Cable");
        SceneManager.MoveGameObjectToScene(_cable, gameObject.scene);
        _line = _cable.AddComponent<LineRenderer>();
        _line.sharedMaterial = mount.CableMaterial;
        _line.positionCount = SegmentCount + 1;
        _line.startWidth = _line.endWidth = 0.003f;
        _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _line.receiveShadows = false;
        for (int i = 0; i < SegmentCount; i++)
        {
            var segment = new GameObject("Cable Segment " + i);
            segment.transform.SetParent(_cable.transform, false);
            segment.transform.position = Exit + Vector3.down * (_length * (i + 1) / SegmentCount);
            var rb = segment.AddComponent<Rigidbody>();
            rb.mass = SegmentMass;
            rb.linearDamping = 1.5f;
            rb.angularDamping = 3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.solverIterations = 8;
            _segments[i] = rb;
            // These bodies bend the cable through joints, without solid contact shapes.
            // A reactivated short cable must never start inside its own/drone colliders.
            var joint = segment.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = i == 0 ? drone : _segments[i - 1];
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = i == 0 ? _exitAnchor : Vector3.zero;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.linearLimit = new SoftJointLimit { limit = _length / SegmentCount, contactDistance = 0.001f };
            joint.enableCollision = false;
            _joints[i] = joint;
        }
        var tip = _segments[SegmentCount - 1].gameObject;
        var trigger = tip.AddComponent<SphereCollider>();
        trigger.radius = HookRadius;
        trigger.isTrigger = true;
        tip.AddComponent<WinchHook>().Initialize(this);
        SetCableActive(false);
    }

    public void Toggle()
    {
        if (IsRigidCapture)
        {
            if (_state == CableState.Attached)
            {
                Release();
                _state = CableState.Stowed;
            }
            else if (_captureTarget != null && _captureTarget.CanAttach)
            {
                var axis = _drone.rotation * _captureDirection;
                float reach = Mathf.Max(HookRadius * 2f, _mount.RigidReach);
                // The capsule covers only the space from the housing bottom to 5cm below it.
                var start = PhysicsExit + axis * HookRadius;
                var end = PhysicsExit + axis * (reach - HookRadius);
                if (_captureTarget.TouchesHook(start, end, HookRadius))
                    AttachCargo(_captureTarget, _drone.gameObject);
            }
            return;
        }
        if (_state == CableState.Stowed)
        {
            _length = MinimumLength;
            // Inactive bodies restore their Transform pose when reactivated. Activate first,
            // then teleport every body before any physics step can solve the joints.
            SetCableActive(true);
            var exit = PhysicsExit;
            for (int i = 0; i < SegmentCount; i++)
            {
                var body = _segments[i];
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                var position = exit + Vector3.down * (_length * (i + 1) / SegmentCount);
                body.transform.SetPositionAndRotation(position, _drone.rotation);
                body.position = position;
                body.rotation = _drone.rotation;
                _joints[i].linearLimit = new SoftJointLimit { limit = _length / SegmentCount, contactDistance = 0.001f };
            }
            _joints[0].connectedAnchor = _exitAnchor;
            for (int i = 0; i < SegmentCount; i++)
            {
                var body = _segments[i];
                body.isKinematic = false;
                body.linearVelocity = _drone.GetPointVelocity(body.position);
                body.angularVelocity = Vector3.zero;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.WakeUp();
            }
            _previousHookPosition = _segments[SegmentCount - 1].position;
            _state = CableState.Extending;
            RefreshLine();
        }
        else if (_state != CableState.Retracting)
        {
            Release();
            _state = CableState.Retracting;
        }
    }

    public void TryAttach(Cargo cargo)
    {
        if (!CanCapture || cargo == null || !cargo.CanAttach) return;
        AttachCargo(cargo, _segments[SegmentCount - 1].gameObject);
    }

    private void AttachCargo(Cargo cargo, GameObject jointOwner)
    {
        _cargo = cargo;
        _state = CableState.Attached;
        _grip = jointOwner.AddComponent<ConfigurableJoint>();
        _grip.connectedBody = cargo.Body;
        _grip.xMotion = _grip.yMotion = _grip.zMotion = ConfigurableJointMotion.Locked;
        _grip.angularXMotion = _grip.angularYMotion = _grip.angularZMotion = ConfigurableJointMotion.Locked;
        _grip.enableCollision = false;
        cargo.PickUp();
    }

    private void Release()
    {
        if (_grip != null)
        {
            // Destroy is deferred; remove all constraint forces immediately.
            _grip.xMotion = _grip.yMotion = _grip.zMotion = ConfigurableJointMotion.Free;
            _grip.angularXMotion = _grip.angularYMotion = _grip.angularZMotion = ConfigurableJointMotion.Free;
            DestroyOwned(_grip);
            _grip = null;
        }
        if (_cargo != null) _cargo.Release();
        _cargo = null;
    }

    private void FixedUpdate()
    {
        if (IsRigidCapture)
        {
            if (_state == CableState.Attached && _cargo == null) { Release(); _state = CableState.Stowed; }
            return;
        }
        if (_state == CableState.Stowed || _mount == null) return;
        if (_state == CableState.Extending || _state == CableState.Retracting)
        {
            _length = Mathf.MoveTowards(_length, _state == CableState.Extending ? MaximumLength : MinimumLength,
                CableSpeed * Time.fixedDeltaTime);
            for (int i = 0; i < SegmentCount; i++)
                _joints[i].linearLimit = new SoftJointLimit { limit = _length / SegmentCount, contactDistance = 0.001f };
            if (_state == CableState.Extending && _length >= MaximumLength) _state = CableState.Hanging;
            else if (_state == CableState.Retracting && _length <= MinimumLength)
            { _state = CableState.Stowed; SetCableActive(false); }
        }
        if (_state == CableState.Attached && _cargo == null) { Release(); _state = CableState.Retracting; }
        if (CanCapture)
        {
            var tip = _segments[SegmentCount - 1].position;
            if (_captureTarget != null && _captureTarget.CanAttach &&
                _captureTarget.TouchesHook(_previousHookPosition, tip, HookRadius))
                TryAttach(_captureTarget);
            _previousHookPosition = tip;
        }
    }

    private void LateUpdate()
    {
        if (IsRigidCapture || _state == CableState.Stowed || _mount == null) return;
        RefreshLine();
    }

    private void RefreshLine()
    {
        _points[0] = Exit;
        for (int i = 0; i < SegmentCount; i++) _points[i + 1] = _segments[i].transform.position;
        _line.SetPositions(_points);
    }

    private void SetCableActive(bool active) => _cable.SetActive(active);
    private void OnDisable()
    {
        Release();
        _state = CableState.Stowed;
        if (_cable != null) SetCableActive(false);
    }
    private static void DestroyOwned(Object owned)
    {
        if (Application.isPlaying) Destroy(owned);
        else DestroyImmediate(owned);
    }
    private void OnDestroy() { if (_cable != null) DestroyOwned(_cable); }
}
