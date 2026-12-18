using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit;
using Zenject;

public sealed class HandTrackingTestPanel : MonoBehaviour
{
    private const float SampleInterval = 1f / 30f;
    private const float GestureHoldTime = 0.09f;
    private const float ShortRayLength = 0.14f;
    private const float FullFistBendDegrees = 120f;
    private const float GripFraction = 0.75f;
    private const float AimGraceTime = 0.22f;

    [SerializeField] private Transform trackingSpace;
    [SerializeField] private Transform view;
    [SerializeField] private GameObject partsMenu;
    [SerializeField] private GameObject systemMenu;
    [SerializeField] private GameObject panel;
    [SerializeField] private Text panelText;
    [SerializeField] private HandSample left;
    [SerializeField] private HandSample right;

    private float _nextSample;
    private float _hidePanelAt;
    private DoubleClapDetector _doubleClap;

    [Inject] private PartHighlightService _highlight;

    private void Awake()
    {
        Prepare(left, HandType.HandLeft);
        Prepare(right, HandType.HandRight);
    }

    private static void Prepare(HandSample hand, HandType type)
    {
        hand.Type = type;
        hand.Interactor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.Interactor.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.Interactor.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.NearInteractor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.Interactor.enabled = false;
        hand.NearInteractor.enabled = false;
        hand.Line.enabled = false;
        hand.Mesh.enabled = false;
    }

    private void OnEnable()
    {
        left.Interactor.hoverEntered.AddListener(OnRayHover);
        right.Interactor.hoverEntered.AddListener(OnRayHover);
        left.Interactor.hoverExited.AddListener(OnRayUnhover);
        right.Interactor.hoverExited.AddListener(OnRayUnhover);
        left.Interactor.selectEntered.AddListener(OnFarGrabStarted);
        right.Interactor.selectEntered.AddListener(OnFarGrabStarted);
    }

    private void OnDisable()
    {
        left.Interactor.hoverEntered.RemoveListener(OnRayHover);
        right.Interactor.hoverEntered.RemoveListener(OnRayHover);
        left.Interactor.hoverExited.RemoveListener(OnRayUnhover);
        right.Interactor.hoverExited.RemoveListener(OnRayUnhover);
        left.Interactor.selectEntered.RemoveListener(OnFarGrabStarted);
        right.Interactor.selectEntered.RemoveListener(OnFarGrabStarted);
        _highlight?.Exit(left.Interactor);
        _highlight?.Exit(right.Interactor);
        SuspendHand(left);
        SuspendHand(right);
        partsMenu.SetActive(false);
        CloseSystemMenu();
        _doubleClap = default;
    }

    private void OnRayHover(HoverEnterEventArgs args)
    {
        if (args.interactableObject.transform.TryGetComponent<DronePartView>(out var part))
            _highlight?.Enter(part, args.interactorObject);
    }

    private void OnRayUnhover(HoverExitEventArgs args)
    {
        if (args.interactableObject.transform.TryGetComponent<DronePartView>(out _))
            _highlight?.Exit(args.interactorObject);
    }

    private void OnFarGrabStarted(SelectEnterEventArgs args)
    {
        var hand = ReferenceEquals(args.interactorObject, left.Interactor) ? left : right;
        hand.FarPivot = hand.Interactor.attachTransform.position;
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now < _nextSample)
            return;

        _nextSample = now + SampleInterval;
        if (panel.activeSelf && now >= _hidePanelAt)
            panel.SetActive(false);

        UpdateHand(left, now);
        UpdateHand(right, now);
        UpdateDoubleClap(now);
    }

    private void LateUpdate()
    {
        DrawRay(left);
        DrawRay(right);
    }

    private static void DrawRay(HandSample hand)
    {
        if (!hand.Interactor.enabled)
            return;

        var ray = hand.Interactor.transform;
        var end = hand.Interactor.TryGetHitInfo(out var hit, out _, out _, out _)
            ? hit : ray.position + ray.forward * ShortRayLength;
        hand.Line.SetPosition(0, ray.position);
        hand.Line.SetPosition(1, end);
        hand.Line.enabled = true;
    }

    private void UpdateHand(HandSample hand, float now)
    {
        var wristPose = default(Pose);
        bool tracked = PXR_HandTracking.GetJointLocations(hand.Type, ref hand.Joints)
            && hand.Joints.isActive != 0 && TryWristPose(hand, out wristPose);
        bool showMesh = tracked && !hand.NearInteractor.hasSelection;
        if (hand.Mesh.enabled != showMesh)
            hand.Mesh.enabled = showMesh;
        hand.ClapPoseValid = false;

        if (!tracked)
        {
            SuspendHand(hand);
            if (hand.Type == HandType.HandLeft)
                partsMenu.SetActive(false);
            return;
        }

        var wristRotation = trackingSpace.rotation * wristPose.rotation;
        var palm = TryPosition(hand, HandJoint.JointPalm, out var palmPosition) ? palmPosition : wristPose.position;
        var grabPosition = trackingSpace.TransformPoint(palm);
        hand.NearInteractor.transform.SetPositionAndRotation(grabPosition, wristRotation);
        hand.NearInteractor.enabled = true;
        hand.NearVolume.enabled = true;

        bool fingersValid = TryFingerBend(hand, HandJoint.JointIndexProximal, out float index)
            & TryFingerBend(hand, HandJoint.JointMiddleProximal, out float middle)
            & TryFingerBend(hand, HandJoint.JointRingProximal, out float ring)
            & TryFingerBend(hand, HandJoint.JointLittleProximal, out float little);
        float gripAlignment = Mathf.Max(Mathf.Max(index, middle), Mathf.Max(ring, little));
        float gripBend = Mathf.Acos(Mathf.Clamp(gripAlignment, -1f, 1f)) * Mathf.Rad2Deg;
        bool wasFist = hand.Fist;
        hand.Fist = fingersValid && gripBend >= (wasFist
            ? hand.PeakGripBend * GripFraction
            : FullFistBendDegrees * GripFraction);
        if (hand.Fist)
            hand.PeakGripBend = wasFist ? Mathf.Max(hand.PeakGripBend, gripBend) : gripBend;
        bool fist = hand.Fist;

        if (!fist && !hand.NearInteractor.hasSelection && !hand.Interactor.hasSelection
            && TryPalmNormal(hand, out var palmNormal))
        {
            hand.ClapPoseValid = true;
            hand.ClapPalm = grabPosition;
            hand.ClapNormal = trackingSpace.TransformDirection(palmNormal);
        }

        var aim = default(HandAimState);
        bool hasAim = PXR_HandTracking.GetAimState(hand.Type, ref aim)
            && (aim.aimStatus & HandAimStatus.AimRayValid) != 0;
        if (hasAim)
        {
            hand.LastAimAt = now;
            hand.AimOffset = trackingSpace.TransformPoint(aim.aimRayPose.Position.ToVector3()) - grabPosition;
            hand.AimRotation = trackingSpace.rotation * aim.aimRayPose.Orientation.ToQuat();
        }

        bool useAim = hasAim || (fist && now - hand.LastAimAt <= AimGraceTime);
        var rayRotation = useAim ? hand.AimRotation : HandRayRotation(hand, wristPose, wristRotation);
        var rayPosition = useAim ? grabPosition + hand.AimOffset : grabPosition;
        hand.Interactor.transform.SetPositionAndRotation(rayPosition, rayRotation);
        hand.Interactor.enabled = true;

        bool pinch = !fist && IsIndexPinching(hand, aim.aimStatus);
        if (pinch && !hand.Triggering)
            ShowFeedback("Щипок\nTrigger", now);
        if (fist && !wasFist)
            ShowFeedback("Кулак\nGrab", now);
        SetTrigger(hand, pinch);
        bool near = fist && !hand.Interactor.hasSelection
            && (hand.NearInteractor.hasSelection || hand.NearInteractor.hasHover);
        bool far = fist && !near && (hand.Interactor.hasHover || hand.Interactor.hasSelection);
        if (far && !hand.FarGrip && hand.Interactor.hasHover)
            hand.FarPivot = hand.Interactor.TryGetCurrent3DRaycastHit(out var hit)
                ? hit.point : hand.Interactor.interactablesHovered[0].transform.position;
        bool keepFarPivot = far || hand.Interactor.hasSelection;
        hand.Interactor.attachTransform.SetPositionAndRotation(keepFarPivot ? hand.FarPivot : grabPosition, wristRotation);
        SetGrab(hand, near, far);

        if (hand.Type != HandType.HandLeft || systemMenu.activeSelf)
            return;

        if (partsMenu.activeSelf)
            FollowPalm(grabPosition);
        bool palmUp = fingersValid && index > 0.83f
            && middle > 0.83f && ring > 0.83f && little > 0.83f && IsLeftPalmUp(hand);
        if (!palmUp)
        {
            hand.PalmSince = float.PositiveInfinity;
            hand.PalmLatched = false;
        }
        else if (float.IsPositiveInfinity(hand.PalmSince))
        {
            hand.PalmSince = now;
        }
        else if (!hand.PalmLatched && now - hand.PalmSince >= GestureHoldTime)
        {
            hand.PalmLatched = true;
            if (!partsMenu.activeSelf)
                FollowPalm(grabPosition);
            partsMenu.SetActive(!partsMenu.activeSelf);
            ShowFeedback(partsMenu.activeSelf ? "Меню деталей открыто" : "Меню деталей закрыто", now);
        }
    }

    private void FollowPalm(Vector3 position)
    {
        var towardMenu = Vector3.ProjectOnPlane(position - view.position, Vector3.up);
        if (towardMenu.sqrMagnitude < 0.0025f)
            towardMenu = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        var facing = Quaternion.LookRotation(towardMenu.normalized, Vector3.up);
        partsMenu.transform.SetPositionAndRotation(position + Vector3.up * 0.17f + facing * Vector3.forward * 0.09f, facing);
    }

    private Quaternion HandRayRotation(HandSample hand, Pose wrist, Quaternion fallback)
    {
        if (!TryPosition(hand, HandJoint.JointMiddleProximal, out var knuckle))
            return fallback;

        var direction = trackingSpace.TransformDirection(knuckle - wrist.position);
        return direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : fallback;
    }

    private static void SuspendHand(HandSample hand)
    {
        SetTrigger(hand, false);
        SetGrab(hand, false, false);
        hand.Interactor.enabled = false;
        hand.NearInteractor.enabled = false;
        hand.NearVolume.enabled = false;
        hand.Line.enabled = false;
        hand.Mesh.enabled = false;
        hand.PalmSince = float.PositiveInfinity;
        hand.PalmLatched = false;
        hand.LastAimAt = float.NegativeInfinity;
        hand.Fist = false;
        hand.ClapPoseValid = false;
    }

    public void CloseSystemMenu() => systemMenu.SetActive(false);

    private void UpdateDoubleClap(float now)
    {
        bool valid = left.ClapPoseValid && right.ClapPoseValid;
        var between = right.ClapPalm - left.ClapPalm;
        float distance = between.magnitude;
        var direction = between.normalized;
        bool facing = Vector3.Dot(left.ClapNormal, direction) > 0.35f
            && Vector3.Dot(right.ClapNormal, -direction) > 0.35f;
        if (!_doubleClap.Sample(now, valid, distance, facing))
            return;

        partsMenu.SetActive(false);
        systemMenu.SetActive(true);
        ShowFeedback("Двойной хлопок\nСистемное меню", now);
    }

    private static void SetTrigger(HandSample hand, bool pressed)
    {
        if (hand.Triggering == pressed)
            return;

        hand.Triggering = pressed;
        float value = pressed ? 1f : 0f;
        hand.Interactor.uiPressInput.QueueManualState(pressed, value, pressed, !pressed);
        hand.Interactor.activateInput.QueueManualState(pressed, value, pressed, !pressed);
    }

    private static void SetGrab(HandSample hand, bool near, bool far)
    {
        if (near != hand.NearGrip)
        {
            hand.NearGrip = near;
            hand.NearInteractor.selectInput.QueueManualState(near, near ? 1f : 0f, near, !near);
        }
        if (far != hand.FarGrip)
        {
            hand.FarGrip = far;
            hand.Interactor.selectInput.QueueManualState(far, far ? 1f : 0f, far, !far);
        }
    }

    private void ShowFeedback(string message, float now)
    {
        panelText.text = message;
        _hidePanelAt = now + 2.5f;
        panel.SetActive(true);
    }

    private static bool IsIndexPinching(HandSample hand, HandAimStatus aim)
    {
        if (!TryPosition(hand, HandJoint.JointThumbTip, out var thumb)
            || !TryPosition(hand, HandJoint.JointIndexTip, out var index)
            || !TryPosition(hand, HandJoint.JointIndexProximal, out var indexBase)
            || !TryPosition(hand, HandJoint.JointLittleProximal, out var littleBase))
            return false;

        const HandAimStatus pinchFlags = HandAimStatus.AimRayTouched | HandAimStatus.AimIndexPinching;
        float maxGap = (aim & pinchFlags) != 0 ? 0.45f : 0.26f;
        return (thumb - index).sqrMagnitude <= (indexBase - littleBase).sqrMagnitude * maxGap * maxGap;
    }

    private bool IsLeftPalmUp(HandSample hand) =>
        TryPalmNormal(hand, out var normal)
        && Vector3.Dot(trackingSpace.TransformDirection(normal), Vector3.up) > 0.7f;

    private static bool TryPalmNormal(HandSample hand, out Vector3 normal)
    {
        normal = default;
        if (!TryPosition(hand, HandJoint.JointWrist, out var wrist)
            || !TryPosition(hand, HandJoint.JointMiddleProximal, out var middle)
            || !TryPosition(hand, HandJoint.JointIndexProximal, out var index)
            || !TryPosition(hand, HandJoint.JointLittleProximal, out var little))
            return false;

        normal = Vector3.Cross(index - little, middle - wrist).normalized;
        if (hand.Type == HandType.HandRight)
            normal = -normal;
        return normal.sqrMagnitude > 0.5f;
    }

    private static bool TryFingerBend(HandSample hand, HandJoint proximal, out float alignment)
    {
        alignment = 0;
        if (!TryPosition(hand, proximal, out var start)
            || !TryPosition(hand, proximal + 1, out var middle)
            || !TryPosition(hand, proximal + 3, out var tip))
            return false;

        alignment = Vector3.Dot((middle - start).normalized, (tip - middle).normalized);
        return true;
    }

    private static bool TryPosition(HandSample hand, HandJoint joint, out Vector3 position)
    {
        position = default;
        var joints = hand.Joints.jointLocations;
        if (joints == null || (int)joint >= joints.Length)
            return false;

        var location = joints[(int)joint];
        if ((location.locationStatus & HandLocationStatus.PositionValid) == 0)
            return false;

        position = location.pose.Position.ToVector3();
        return true;
    }

    private static bool TryWristPose(HandSample hand, out Pose pose)
    {
        pose = default;
        if (!TryPosition(hand, HandJoint.JointWrist, out var position))
            return false;

        var wrist = hand.Joints.jointLocations[(int)HandJoint.JointWrist];
        if ((wrist.locationStatus & HandLocationStatus.OrientationValid) == 0)
            return false;

        pose = new Pose(position, wrist.pose.Orientation.ToQuat());
        return true;
    }

    [System.Serializable]
    private sealed class HandSample
    {
        public XRRayInteractor Interactor;
        public XRDirectInteractor NearInteractor;
        public SphereCollider NearVolume;
        public LineRenderer Line;
        public Renderer Mesh;

        [System.NonSerialized] public HandType Type;
        [System.NonSerialized] public HandJointLocations Joints;
        [System.NonSerialized] public Vector3 AimOffset;
        [System.NonSerialized] public Quaternion AimRotation;
        [System.NonSerialized] public float LastAimAt = float.NegativeInfinity;
        [System.NonSerialized] public float PalmSince = float.PositiveInfinity;
        [System.NonSerialized] public bool PalmLatched;
        [System.NonSerialized] public bool Triggering;
        [System.NonSerialized] public bool NearGrip;
        [System.NonSerialized] public bool FarGrip;
        [System.NonSerialized] public bool Fist;
        [System.NonSerialized] public float PeakGripBend;
        [System.NonSerialized] public Vector3 FarPivot;
        [System.NonSerialized] public bool ClapPoseValid;
        [System.NonSerialized] public Vector3 ClapPalm;
        [System.NonSerialized] public Vector3 ClapNormal;
    }

    private struct DoubleClapDetector
    {
        private const float ContactDistance = 0.105f;
        private const float RearmDistance = 0.19f;
        private const float MinimumGap = 0.12f;
        private const float MaximumGap = 0.68f;
        private bool _armed;
        private bool _previousValid;
        private float _previousDistance;
        private float _previousAt;
        private float _fastApproachUntil;
        private float _firstClapAt;
        private float _cooldownUntil;

        public bool Sample(float now, bool valid, float distance, bool facing)
        {
            if (!valid)
            {
                _previousValid = false;
                _fastApproachUntil = 0f;
                return false;
            }

            if (distance >= RearmDistance)
                _armed = true;
            if (_previousValid && facing && distance < RearmDistance
                && _previousDistance - distance >= 0.25f * (now - _previousAt))
                _fastApproachUntil = now + 0.1f;

            bool clap = _armed && _previousValid && facing && now >= _cooldownUntil
                && _fastApproachUntil > now && _previousDistance > ContactDistance && distance <= ContactDistance;
            _previousValid = true;
            _previousDistance = distance;
            _previousAt = now;
            if (!clap)
                return false;

            _armed = false;
            _fastApproachUntil = 0f;
            float gap = now - _firstClapAt;
            if (_firstClapAt > 0f && gap >= MinimumGap && gap <= MaximumGap)
            {
                _firstClapAt = 0f;
                _cooldownUntil = now + 0.35f;
                return true;
            }

            _firstClapAt = now;
            return false;
        }
    }
}
