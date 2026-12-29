using UnityEngine;
using UnityEngine.SceneManagement;

// One hard distance constraint avoids elastic error accumulating through a light chain.
public sealed class FlightWinch : MonoBehaviour
{
    private const int SegmentCount = 1;
    private const float MaximumLength = .20f;
    private const float MinimumLength = .018f;
    private const float CableSpeed = .10f;
    private const float SegmentMass = .045f;
    private const float HookRadius = .015f;
    private const float CargoSwingDegrees = 20f;
    private readonly Rigidbody[] _segments = new Rigidbody[SegmentCount];
    private readonly ConfigurableJoint[] _joints = new ConfigurableJoint[SegmentCount];
    private readonly Vector3[] _points = new Vector3[SegmentCount + 1];
    private Rigidbody _drone;
    private WinchMount _mount;
    private LineRenderer _line;
    private GameObject _cable;
    private Cargo _cargo;
    private ConfigurableJoint _grip;
    private Collider[] _payloadShapes;
    private Collider[] _payloadIgnoredShapes;
    private Cargo _captureTarget;
    private Collider[] _droneColliders;
    private Transform _hookParent;
    private Vector3 _hookLocalPosition, _hookLocalScale, _hookCargoOffset;
    private Quaternion _hookLocalRotation, _hookRotationInDrone;
    private Vector3 _cableAnchor, _rigidGripAnchor, _previousHookPosition, _captureDirection;
    private float _length = MinimumLength;
    private float _internalLength;
    private float _jawOpen = 1f;
    private bool _rigidClosed;
    private bool _rigidCapturePending;
    private Quaternion _jawOpenRotation, _jawClosedRotation;
    private enum CableState { Stowed, Extending, Hanging, Attached, Retracting, Closed }
    private CableState _state;
    private bool IsRigidCapture => _mount != null && _mount.RigidCapture;
    public bool CanCapture => !IsRigidCapture && (_state == CableState.Extending || _state == CableState.Hanging);
    public float SuspendedMass => isActiveAndEnabled && _state != CableState.Stowed
        ? (IsRigidCapture ? 0f : SegmentCount * SegmentMass) +
            (_cargo != null && _cargo.IsAttached && _cargo.Body != null ? _cargo.Body.mass : 0f)
        : 0f;
    private Vector3 Exit => _mount.transform.TransformPoint(_mount.CableExit);
    private Vector3 BodyPoint(Vector3 local) =>
        _drone.position + _drone.rotation * Vector3.Scale(local, _drone.transform.lossyScale);
    private static Vector3 InverseBodyPoint(Rigidbody body, Vector3 world)
    {
        var local = Quaternion.Inverse(body.rotation) * (world - body.position);
        var scale = body.transform.lossyScale;
        return new Vector3(local.x / scale.x, local.y / scale.y, local.z / scale.z);
    }
    public Vector3 CapturePoint => IsRigidCapture ? BodyPoint(_rigidGripAnchor) :
        _segments[SegmentCount - 1].position + _segments[SegmentCount - 1].rotation * _hookCargoOffset;
    private float CaptureRadius => _mount.HookVisual != null || _mount.RigidCargoAnchor != null
        ? _mount.CaptureRadius : HookRadius;

    public void Initialize(Rigidbody drone, WinchMount mount, Cargo captureTarget = null)
    {
        _drone = drone;
        _mount = mount;
        _captureTarget = captureTarget;
        _captureDirection = drone.transform.InverseTransformDirection(-mount.transform.up);
        if (IsRigidCapture)
        {
            var point = mount.RigidCargoAnchor != null ? mount.RigidCargoAnchor.position :
                Exit - mount.transform.up * mount.RigidReach;
            _rigidGripAnchor = drone.transform.InverseTransformPoint(point);
            _jawOpenRotation = Quaternion.Euler(0f, mount.JawOpenAngle, 0f);
            _jawClosedRotation = Quaternion.Euler(0f, mount.JawClosedAngle, 0f);
            SetJaws(1f);
            return;
        }

        _hookRotationInDrone = Quaternion.identity;
        if (mount.HookVisual != null)
        {
            _hookParent = mount.HookVisual.parent;
            _hookLocalPosition = mount.HookVisual.localPosition;
            _hookLocalRotation = mount.HookVisual.localRotation;
            _hookLocalScale = mount.HookVisual.localScale;
            _hookRotationInDrone = Quaternion.Inverse(drone.rotation) * mount.HookVisual.rotation;
            var top = mount.HookCableAnchor != null ? mount.HookCableAnchor.position : Exit;
            var bottom = mount.HookCargoAnchor != null ? mount.HookCargoAnchor.position : top;
            _hookCargoOffset = Quaternion.Inverse(mount.HookVisual.rotation) * (bottom - top);
            // The initial 18mm of constraint length is inside the housing. The visible
            // hook starts flush at the outlet, without teleporting down on activation.
            _internalLength = MinimumLength;
            _droneColliders = drone.GetComponentsInChildren<Collider>();
        }
        _cableAnchor = drone.transform.InverseTransformPoint(Exit + mount.transform.up * _internalLength);
        _cable = new GameObject("Winch Cable");
        SceneManager.MoveGameObjectToScene(_cable, gameObject.scene);
        _line = _cable.AddComponent<LineRenderer>();
        _line.sharedMaterial = mount.CableMaterial;
        _line.positionCount = SegmentCount + 1;
        _line.startWidth = _line.endWidth = .0015f;
        _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _line.receiveShadows = false;
        for (int i = 0; i < SegmentCount; i++)
        {
            var segment = new GameObject("Cable Segment " + i);
            segment.transform.SetParent(_cable.transform, false);
            segment.transform.position = BodyPoint(_cableAnchor) +
                drone.rotation * _captureDirection * (_length * (i + 1) / SegmentCount);
            var rb = segment.AddComponent<Rigidbody>();
            rb.mass = SegmentMass;
            rb.linearDamping = 1.5f;
            rb.angularDamping = 3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.solverIterations = 16;
            rb.solverVelocityIterations = 8;
            _segments[i] = rb;
            var joint = segment.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = i == 0 ? drone : _segments[i - 1];
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = i == 0 ? _cableAnchor : Vector3.zero;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.linearLimit = new SoftJointLimit { limit = _length / SegmentCount, contactDistance = .001f };
            joint.enableCollision = false;
            _joints[i] = joint;
        }
        var tip = _segments[SegmentCount - 1].gameObject;
        var trigger = tip.AddComponent<SphereCollider>();
        trigger.center = _hookCargoOffset;
        trigger.radius = CaptureRadius;
        trigger.isTrigger = true;
        tip.AddComponent<WinchHook>().Initialize(this);
        SetCableActive(false);
    }

    public void Toggle()
    {
        if (IsRigidCapture)
        {
            _rigidClosed = !_rigidClosed;
            _rigidCapturePending = _rigidClosed;
            if (!_rigidClosed) Release();
            _state = _rigidClosed ? CableState.Closed : CableState.Stowed;
            return;
        }
        if (_state == CableState.Stowed)
        {
            _length = MinimumLength;
            SetCableActive(true);
            var start = BodyPoint(_cableAnchor);
            var direction = _drone.rotation * _captureDirection;
            for (int i = 0; i < SegmentCount; i++)
            {
                var body = _segments[i];
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                var position = start + direction * (_length * (i + 1) / SegmentCount);
                var rotation = i == SegmentCount - 1 ? _drone.rotation * _hookRotationInDrone : _drone.rotation;
                body.transform.SetPositionAndRotation(position, rotation);
                body.position = position;
                body.rotation = rotation;
                _joints[i].linearLimit = new SoftJointLimit { limit = _length / SegmentCount, contactDistance = .001f };
            }
            _joints[0].connectedAnchor = _cableAnchor;
            DeployHookVisual();
            for (int i = 0; i < SegmentCount; i++)
            {
                var body = _segments[i];
                body.isKinematic = false;
                body.linearVelocity = _drone.GetPointVelocity(body.worldCenterOfMass);
                body.angularVelocity = _drone.angularVelocity;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.WakeUp();
            }
            _previousHookPosition = CapturePoint;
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
        AttachCargo(cargo, _segments[SegmentCount - 1]);
    }

    private void AttachCargo(Cargo cargo, Rigidbody owner)
    {
        var point = CapturePoint;
        _cargo = cargo;
        // A held payload must not fight its own carrier/hook collision constraints.
        // Cache at capture time, including the flight-generated propeller disks.
        _payloadShapes = cargo.GetComponentsInChildren<Collider>();
        _payloadIgnoredShapes = _drone.GetComponentsInChildren<Collider>();
        foreach (var payload in _payloadShapes)
            foreach (var shape in _payloadIgnoredShapes)
                if (payload != null && shape != null && shape.attachedRigidbody == _drone)
                    Physics.IgnoreCollision(payload, shape, true);
        if (_mount.HookCollider != null)
            foreach (var payload in _payloadShapes)
                if (payload != null) Physics.IgnoreCollision(payload, _mount.HookCollider, true);
        _state = CableState.Attached;
        _grip = owner.gameObject.AddComponent<ConfigurableJoint>();
        _grip.autoConfigureConnectedAnchor = false;
        _grip.connectedBody = cargo.Body;
        _grip.anchor = InverseBodyPoint(owner, point);
        _grip.connectedAnchor = InverseBodyPoint(cargo.Body, point);
        _grip.xMotion = _grip.yMotion = _grip.zMotion = ConfigurableJointMotion.Locked;
        var angularMotion = IsRigidCapture ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
        _grip.angularXMotion = _grip.angularYMotion = _grip.angularZMotion = angularMotion;
        if (!IsRigidCapture)
        {
            // Balance effective masses only in this grip solver. The tiny offset
            // hook otherwise oscillates against a heavier payload; actual masses stay intact.
            _grip.massScale = 1f;
            _grip.lowAngularXLimit = new SoftJointLimit { limit = -CargoSwingDegrees };
            _grip.highAngularXLimit = new SoftJointLimit { limit = CargoSwingDegrees };
            _grip.angularYLimit = _grip.angularZLimit = new SoftJointLimit { limit = CargoSwingDegrees };
        }
        _grip.enableCollision = false;
        cargo.PickUp();
    }

    private void Release()
    {
        if (_payloadShapes != null)
            foreach (var payload in _payloadShapes)
            {
                if (payload == null) continue;
                if (_payloadIgnoredShapes != null)
                    foreach (var shape in _payloadIgnoredShapes)
                        if (shape != null && shape.attachedRigidbody == _drone)
                            Physics.IgnoreCollision(payload, shape, false);
                if (_mount != null && _mount.HookCollider != null)
                    Physics.IgnoreCollision(payload, _mount.HookCollider, false);
            }
        _payloadShapes = _payloadIgnoredShapes = null;
        if (_grip != null)
        {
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
        if (_mount == null || _drone == null) return;
        if (IsRigidCapture)
        {
            float target = _rigidClosed ? 0f : 1f;
            if (_jawOpen != target)
                SetJaws(Mathf.MoveTowards(_jawOpen, target, Time.fixedDeltaTime / Mathf.Max(.02f, _mount.JawTravelSeconds)));
            if (_rigidCapturePending && _jawOpen == 0f)
            {
                _rigidCapturePending = false;
                if (_captureTarget != null && _captureTarget.CanAttach &&
                    _captureTarget.TouchesHook(CapturePoint, CapturePoint, CaptureRadius))
                    AttachCargo(_captureTarget, _drone);
            }
            if (_state == CableState.Attached && (_cargo == null || !_cargo.CanRemainAttached))
            { Release(); _state = CableState.Closed; }
            return;
        }
        if (_state == CableState.Stowed) return;
        if (_state == CableState.Extending || _state == CableState.Retracting)
        {
            float target = _state == CableState.Extending ? MaximumLength + _internalLength : MinimumLength;
            _length = Mathf.MoveTowards(_length, target, CableSpeed * Time.fixedDeltaTime);
            for (int i = 0; i < SegmentCount; i++)
                _joints[i].linearLimit = new SoftJointLimit { limit = _length / SegmentCount, contactDistance = .001f };
            if (_state == CableState.Extending && _length >= target) _state = CableState.Hanging;
            else if (_state == CableState.Retracting && _length <= MinimumLength)
            { _state = CableState.Stowed; SetCableActive(false); }
        }
        if (_state == CableState.Attached && (_cargo == null || !_cargo.CanRemainAttached))
        { Release(); _state = CableState.Retracting; }
        if (CanCapture)
        {
            var tip = CapturePoint;
            if (_captureTarget != null && _captureTarget.CanAttach &&
                _captureTarget.TouchesHook(_previousHookPosition, tip, CaptureRadius))
                TryAttach(_captureTarget);
            _previousHookPosition = tip;
        }
    }

    private void SetJaws(float open)
    {
        _jawOpen = open;
        var rotation = Quaternion.Slerp(_jawClosedRotation, _jawOpenRotation, open);
        var jaws = _mount.RigidJaws;
        if (jaws == null) return;
        for (int i = 0; i < jaws.Length; i++)
            if (jaws[i] != null) jaws[i].localRotation = rotation;
    }

    private void DeployHookVisual()
    {
        if (_mount.HookVisual == null) return;
        var tip = _segments[SegmentCount - 1];
        _mount.HookVisual.SetParent(tip.transform, true);
        if (_mount.HookCollider == null) return;
        tip.centerOfMass = tip.transform.InverseTransformPoint(
            _mount.HookCollider.transform.TransformPoint(_mount.HookCollider.center));
        // The hook can hit the world, but must never collide with its own drone.
        for (int i = 0; i < _droneColliders.Length; i++)
        {
            var shape = _droneColliders[i];
            if (shape != null && shape.enabled && shape.gameObject.activeInHierarchy &&
                shape != _mount.HookCollider && shape.attachedRigidbody == _drone)
                Physics.IgnoreCollision(_mount.HookCollider, shape);
        }
    }

    private void RestoreHookVisual()
    {
        if (_mount == null || _mount.HookVisual == null || _hookParent == null) return;
        var visual = _mount.HookVisual;
        visual.SetParent(_hookParent, false);
        visual.localPosition = _hookLocalPosition;
        visual.localRotation = _hookLocalRotation;
        visual.localScale = _hookLocalScale;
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

    private void SetCableActive(bool active)
    {
        if (!active) RestoreHookVisual();
        _cable.SetActive(active);
    }

    private void OnDisable()
    {
        Release();
        _state = CableState.Stowed;
        _rigidClosed = _rigidCapturePending = false;
        if (_mount != null && IsRigidCapture) SetJaws(1f);
        if (_cable != null) SetCableActive(false);
    }

    private static void DestroyOwned(Object owned)
    {
        if (Application.isPlaying) Destroy(owned);
        else DestroyImmediate(owned);
    }

    private void OnDestroy() { if (_cable != null) DestroyOwned(_cable); }
}

