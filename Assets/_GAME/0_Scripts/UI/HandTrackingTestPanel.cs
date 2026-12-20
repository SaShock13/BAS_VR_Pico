using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Zenject;

public sealed class HandTrackingTestPanel : MonoBehaviour
{
    private const float SampleInterval = 1f / 30f;
    private const float GestureHoldTime = 0.09f;
    private const float PalmReleaseTime = 0.12f;
    private const float PalmOpenAlignment = 0.7f;
    private const float PalmKeepAlignment = 0.5f;
    private const float ShortRayLength = 0.14f;
    private const float FullFistBendDegrees = 120f;
    private const float GripFraction = 0.75f;
    private const float AimGraceTime = 0.22f;
    private const float GripReleaseTime = 0.09f;
    private const float GripTrackingGrace = 0.22f;

    [SerializeField] private Transform trackingSpace;
    [SerializeField] private Transform view;
    [SerializeField] private LeftHandMenu assemblyMenu;
    [SerializeField] private GameObject partsMenu;
    [SerializeField] private GameObject systemMenu;
    [SerializeField] private GameObject panel;
    [SerializeField] private Text panelText;
    [SerializeField] private HandSample left;
    [SerializeField] private HandSample right;

    private float _nextSample;
    private float _hidePanelAt;
    private DoubleClapDetector _doubleClap;
    private bool _handsActive;
    private bool _warnedForHandSession;
    private bool _detailHeld;
    private float _lastDetailPoseAt;

    [Inject] private PartHighlightService _highlight;
    [Inject] private ISelectionService _selection;
    [Inject] private IEventBus _events;
    [InjectOptional] private HandTrackingWarning _handWarning;

    private void Awake()
    {
        Prepare(left, HandType.HandLeft);
        Prepare(right, HandType.HandRight);
        _handsActive = assemblyMenu == null;
    }

    private static void Prepare(HandSample hand, HandType type)
    {
        hand.Type = type;
        hand.Interactor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.Interactor.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.Interactor.uiPressInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.NearInteractor.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
        hand.Interactor.rayOriginTransform = hand.Interactor.transform;
        hand.Interactor.manipulateAttachTransform = false;
        hand.Interactor.blockUIOnInteractableSelection = true;
        hand.RayMask = hand.Interactor.raycastMask;
        hand.Interactor.keepSelectedTargetValid = true;
        hand.NearInteractor.keepSelectedTargetValid = true;
        hand.Interactor.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
        hand.NearInteractor.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.StateChange;
        hand.Interactor.selectFilters.Add(hand);
        hand.NearInteractor.selectFilters.Add(hand);
        hand.Interactor.enabled = false;
        hand.NearInteractor.enabled = false;
        hand.Line.enabled = false;
        hand.Mesh.enabled = false;
    }

    private void Start()
    {
        left.Interactor.attachTransform = left.FarAttach.GetOrCreateAnchorTransform(true);
        right.Interactor.attachTransform = right.FarAttach.GetOrCreateAnchorTransform(true);
    }

    private void OnEnable()
    {
        left.Interactor.hoverEntered.AddListener(OnRayHover);
        right.Interactor.hoverEntered.AddListener(OnRayHover);
        left.Interactor.hoverExited.AddListener(OnRayUnhover);
        right.Interactor.hoverExited.AddListener(OnRayUnhover);
        left.Interactor.selectEntered.AddListener(OnFarGrabStarted);
        right.Interactor.selectEntered.AddListener(OnFarGrabStarted);
        left.Interactor.selectExited.AddListener(OnFarGrabEnded);
        right.Interactor.selectExited.AddListener(OnFarGrabEnded);
        left.NearInteractor.selectEntered.AddListener(OnNearGrabStarted);
        right.NearInteractor.selectEntered.AddListener(OnNearGrabStarted);
        if (assemblyMenu != null && Application.platform == RuntimePlatform.Android)
        {
            PXR_Plugin.System.InputDeviceChanged += OnInputDeviceChanged;
            OnInputDeviceChanged((int)PXR_HandTracking.GetActiveInputDevice());
        }
    }

    private void OnDisable()
    {
        left.Interactor.hoverEntered.RemoveListener(OnRayHover);
        right.Interactor.hoverEntered.RemoveListener(OnRayHover);
        left.Interactor.hoverExited.RemoveListener(OnRayUnhover);
        right.Interactor.hoverExited.RemoveListener(OnRayUnhover);
        left.Interactor.selectEntered.RemoveListener(OnFarGrabStarted);
        right.Interactor.selectEntered.RemoveListener(OnFarGrabStarted);
        left.Interactor.selectExited.RemoveListener(OnFarGrabEnded);
        right.Interactor.selectExited.RemoveListener(OnFarGrabEnded);
        left.NearInteractor.selectEntered.RemoveListener(OnNearGrabStarted);
        right.NearInteractor.selectEntered.RemoveListener(OnNearGrabStarted);
        if (assemblyMenu != null && Application.platform == RuntimePlatform.Android)
            PXR_Plugin.System.InputDeviceChanged -= OnInputDeviceChanged;
        _highlight?.Exit(left.Interactor);
        _highlight?.Exit(right.Interactor);
        SuspendHands();
        if (systemMenu != null)
            CloseSystemMenu();
    }

    private bool _applicationPaused;

    private void OnInputDeviceChanged(int device)
    {
        if (_applicationPaused) return;
        _handsActive = device == (int)ActiveInputDevice.HandTrackingActive;
        if (left.Model != null) left.Model.enabled = _handsActive;
        if (right.Model != null) right.Model.enabled = _handsActive;
        if (!_handsActive)
            SuspendHands();
    }

    private void OnApplicationPause(bool paused)
    {
        if (assemblyMenu == null || Application.platform != RuntimePlatform.Android) return;
        _applicationPaused = paused;
        if (paused)
        {
            _handsActive = false;
            SuspendHands();
        }
        else RefreshPicoInputMode();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused && assemblyMenu != null && Application.platform == RuntimePlatform.Android)
            RefreshPicoInputMode();
    }

    private async void RefreshPicoInputMode()
    {
        await Awaitable.NextFrameAsync();
        if (this != null && isActiveAndEnabled)
            OnInputDeviceChanged((int)PXR_HandTracking.GetActiveInputDevice());
    }

    private void SuspendHands()
    {
        _warnedForHandSession = false;
        SuspendHand(left);
        SuspendHand(right);
        SetDetailHeld(false);
        if (!_handsActive || !isActiveAndEnabled)
        {
            if (left.Model != null) left.Model.enabled = false;
            if (right.Model != null) right.Model.enabled = false;
        }
        ClosePartsMenu();
        assemblyMenu?.CloseFromHand();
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
        hand.FarAttach.MoveTo(hand.Interactor.attachTransform.position);
        StopRayQueries(hand, true);
        SelectAssemblyPart(args.interactableObject.transform, false);
    }

    private void OnFarGrabEnded(SelectExitEventArgs args)
    {
        var hand = ReferenceEquals(args.interactorObject, left.Interactor) ? left : right;
        hand.FarAttach.ResetOffset();
    }

    private void OnNearGrabStarted(SelectEnterEventArgs args)
    {
        var hand = ReferenceEquals(args.interactorObject, left.NearInteractor) ? left : right;
        hand.Line.enabled = false;
        hand.Mesh.enabled = false;
        SelectAssemblyPart(args.interactableObject.transform, false);
    }

    private void SelectAssemblyPart(Transform target, bool playSound)
    {
        if (assemblyMenu == null || !target.TryGetComponent<DronePartView>(out var part))
            return;

        _selection.Select(new SelectionTarget(SelectionType.Part, part.InstanceId));
        if (playSound)
            _events.Publish(new PlaySFXRequest { SFXId = SFXId.PartSelected, Position = part.transform.position });
    }

    private void Update()
    {
        if (!_handsActive)
            return;

        float now = Time.unscaledTime;
        if (now < _nextSample)
            return;

        _nextSample = now + SampleInterval;
        if (panel != null && panel.activeSelf && now >= _hidePanelAt)
            panel.SetActive(false);

        UpdateHand(left, now);
        UpdateHand(right, now);
        UpdateDoubleClap(now);
    }

    private void LateUpdate()
    {
        if (left.Interactor.hasSelection) left.FarAttach.DoUpdate(Time.unscaledDeltaTime);
        if (right.Interactor.hasSelection) right.FarAttach.DoUpdate(Time.unscaledDeltaTime);
        DrawRay(left);
        DrawRay(right);
    }

    private static void DrawRay(HandSample hand)
    {
        if (!hand.Interactor.enabled || hand.Interactor.hasSelection || hand.NearInteractor.hasSelection)
            return;

        var ray = hand.Interactor.transform;
        var end = hand.Interactor.TryGetHitInfo(out var hit, out _, out _, out _)
            ? hit : ray.position + ray.forward * ShortRayLength;
        if (hand.Interactor.TryGetCurrentUIRaycastResult(out var uiHit)
            && uiHit.module is CurvedScreenRaycaster curved
            && curved.TryGetSurfacePoint(hand.Interactor, out var surfacePoint))
            end = surfacePoint;
        hand.Line.SetPosition(0, ray.position);
        hand.Line.SetPosition(1, end);
        hand.Line.enabled = true;
    }

    private void UpdateHand(HandSample hand, float now)
    {
        var wristPose = default(Pose);
        bool tracked = PXR_HandTracking.GetJointLocations(hand.Type, ref hand.Joints)
            && hand.Joints.isActive != 0 && TryWristPose(hand, out wristPose);
        bool nearSelected = hand.NearInteractor.hasSelection;
        bool farSelected = hand.Interactor.hasSelection;
        bool hasGrip = nearSelected || farSelected;
        bool showMesh = tracked && !nearSelected;
        if (hand.Mesh.enabled != showMesh)
            hand.Mesh.enabled = showMesh;
        hand.ClapPoseValid = false;

        if (!tracked)
        {
            if (hasGrip && now - hand.LastTrackedAt <= GripTrackingGrace)
                return;

            SuspendHand(hand);
            if (hand.Type == HandType.HandLeft)
            {
                ClosePartsMenu();
                assemblyMenu?.CloseFromHand();
                SetDetailHeld(false);
            }
            return;
        }

        hand.LastTrackedAt = now;
        if (!_warnedForHandSession && assemblyMenu != null && Application.platform == RuntimePlatform.Android)
        {
            _warnedForHandSession = true;
            _handWarning?.ShowForTrackedHands();
        }
        var wristRotation = trackingSpace.rotation * wristPose.rotation;
        var palm = TryPosition(hand, HandJoint.JointPalm, out var palmPosition) ? palmPosition : wristPose.position;
        var grabPosition = trackingSpace.TransformPoint(palm);
        hand.FarAttach.transformToFollow.SetPositionAndRotation(grabPosition, wristRotation);
        hand.NearInteractor.transform.SetPositionAndRotation(grabPosition, wristRotation);
        hand.NearInteractor.enabled = true;
        hand.NearVolume.enabled = !hasGrip;

        bool fingersValid = TryFingerBend(hand, HandJoint.JointIndexProximal, out float index)
            & TryFingerBend(hand, HandJoint.JointMiddleProximal, out float middle)
            & TryFingerBend(hand, HandJoint.JointRingProximal, out float ring)
            & TryFingerBend(hand, HandJoint.JointLittleProximal, out float little);
        float gripAlignment = Mathf.Max(Mathf.Max(index, middle), Mathf.Max(ring, little));
        float gripBend = Mathf.Acos(Mathf.Clamp(gripAlignment, -1f, 1f)) * Mathf.Rad2Deg;
        bool wasFist = hand.Fist;
        UpdateFist(hand, fingersValid, gripBend, now);
        bool fist = hand.Fist;

        if (assemblyMenu != null && hand.Type == HandType.HandLeft)
        {
            if (fingersValid)
            {
                _lastDetailPoseAt = now;
                float curlLimit = _detailHeld ? 0.55f : 0.25f;
                SetDetailHeld((_detailHeld || index > 0.7f) && middle < curlLimit && ring < curlLimit && little < curlLimit);
            }
            else if (_detailHeld && now - _lastDetailPoseAt > GripTrackingGrace)
            {
                SetDetailHeld(false);
            }
        }

        if (!fist && !hasGrip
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

        bool pinch = !hasGrip && !fist && IsIndexPinching(hand, aim.aimStatus);
        bool useAim = hasAim || ((fist || pinch || hand.Triggering) && now - hand.LastAimAt <= AimGraceTime);
        var rayRotation = useAim ? hand.AimRotation : HandRayRotation(hand, wristPose, wristRotation);
        var rayPosition = useAim ? grabPosition + hand.AimOffset : grabPosition;
        hand.Interactor.transform.SetPositionAndRotation(rayPosition, rayRotation);
        hand.Interactor.enabled = !nearSelected;
        StopRayQueries(hand, farSelected);
        if (hasGrip)
            hand.Line.enabled = false;

        if (pinch && !hand.Triggering)
        {
            ShowFeedback("Щипок\nTrigger", now);
            if (assemblyMenu != null && hand.Interactor.hasHover)
            {
                hand.Interactor.TryGetCurrentRaycast(out _, out _, out _, out _, out var uiHitClosest);
                bool curvedUiHit = hand.Interactor.TryGetCurrentUIRaycastResult(out var uiHit)
                    && uiHit.module is CurvedScreenRaycaster;
                if (!uiHitClosest && !curvedUiHit)
                    SelectAssemblyPart(hand.Interactor.interactablesHovered[0].transform, true);
            }
        }
        if (fist && !wasFist)
            ShowFeedback("Кулак\nGrab", now);
        SetTrigger(hand, pinch);
        if (!fist && fingersValid && !hasGrip)
        {
            hand.GripTarget = null;
            hand.GripAttempted = false;
        }
        else if (fist && !hand.GripAttempted && !hasGrip)
        {
            FindGripTarget(hand);
            hand.GripAttempted = hand.GripTarget != null;
        }

        bool near = fist && hand.GripTarget != null && hand.GripIsNear;
        bool far = fist && hand.GripTarget != null && !hand.GripIsNear;
        SetGrab(hand, near, far);

        if (hand.Type != HandType.HandLeft)
            return;

        bool fingersOpen = fingersValid && index > 0.83f && middle > 0.83f && ring > 0.83f && little > 0.83f;
        if (assemblyMenu != null)
        {
            UpdateAssemblyMenus(hand, grabPosition, fingersOpen, now);
            return;
        }

        if (systemMenu.activeSelf)
            return;
        if (partsMenu.activeSelf)
            ApplyPartsPose(GetPartsPose(grabPosition));
        bool palmUp = fingersOpen && GetPalmUpAlignment(hand) >= PalmOpenAlignment;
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
            var pose = GetPartsPose(grabPosition);
            if (!partsMenu.activeSelf)
                ApplyPartsPose(pose);
            partsMenu.SetActive(!partsMenu.activeSelf);
            ShowFeedback(partsMenu.activeSelf ? "Меню деталей открыто" : "Меню деталей закрыто", now);
        }
    }

    private static void UpdateFist(HandSample hand, bool fingersValid, float bend, float now)
    {
        if (!hand.Fist)
        {
            if (fingersValid && bend >= FullFistBendDegrees * GripFraction)
            {
                hand.Fist = true;
                hand.PeakGripBend = bend;
            }
            return;
        }

        if (fingersValid && bend >= hand.PeakGripBend * GripFraction)
        {
            hand.PeakGripBend = Mathf.Max(hand.PeakGripBend, bend);
            hand.ReleaseSince = float.PositiveInfinity;
            return;
        }

        if (float.IsPositiveInfinity(hand.ReleaseSince))
            hand.ReleaseSince = now;
        else if (now - hand.ReleaseSince >= (fingersValid ? GripReleaseTime : GripTrackingGrace))
        {
            hand.Fist = false;
            hand.ReleaseSince = float.PositiveInfinity;
        }
    }

    private static void FindGripTarget(HandSample hand)
    {
        hand.GripTarget = FirstGrabInteractable(hand.NearInteractor);
        hand.GripIsNear = hand.GripTarget != null;
        if (hand.GripIsNear)
            return;

        hand.GripTarget = FirstGrabInteractable(hand.Interactor);
        if (hand.GripTarget == null)
            return;

        var position = hand.Interactor.TryGetCurrent3DRaycastHit(out var hit)
            ? hit.point : hand.GripTarget.transform.position;
        hand.FarAttach.MoveTo(position);
    }

    private static XRGrabInteractable FirstGrabInteractable(XRBaseInteractor interactor)
    {
        var hovered = interactor.interactablesHovered;
        for (int i = 0; i < hovered.Count; i++)
            if (hovered[i] is XRGrabInteractable grab && !grab.isSelected)
                return grab;
        return null;
    }

    private static void StopRayQueries(HandSample hand, bool stop)
    {
        if (hand.RayQueriesStopped == stop)
            return;

        hand.RayQueriesStopped = stop;
        hand.Interactor.raycastMask = stop ? (LayerMask)0 : hand.RayMask;
        if (stop)
            hand.Line.enabled = false;
    }

    private void SetDetailHeld(bool held)
    {
        if (_detailHeld == held)
            return;
        _detailHeld = held;
        _events?.Publish(new SetAssemblyDetailModeRequest { IsHeld = held, FromHandTracking = true });
    }

    private void UpdateAssemblyMenus(HandSample hand, Vector3 palmPosition, bool fingersOpen, float now)
    {
        if (assemblyMenu.SystemMenuEnabled)
        {
            hand.PalmSince = float.PositiveInfinity;
            assemblyMenu.MoveSystemWithHand(GetPartsPose(palmPosition));
            return;
        }

        float alignment = GetPalmUpAlignment(hand);
        if (assemblyMenu.PartsFollowHand)
        {
            if (alignment >= PalmKeepAlignment)
                hand.PalmDownSince = float.PositiveInfinity;
            else if (float.IsPositiveInfinity(hand.PalmDownSince))
                hand.PalmDownSince = now;
            else if (now - hand.PalmDownSince >= PalmReleaseTime)
            {
                hand.PalmSince = float.PositiveInfinity;
                assemblyMenu.ClosePartsFromHand();
                return;
            }

            assemblyMenu.MovePartsWithHand(GetPartsPose(palmPosition));
            return;
        }

        if (!fingersOpen || alignment < PalmOpenAlignment)
        {
            hand.PalmSince = float.PositiveInfinity;
            return;
        }

        if (float.IsPositiveInfinity(hand.PalmSince))
            hand.PalmSince = now;
        else if (now - hand.PalmSince >= GestureHoldTime)
        {
            hand.PalmDownSince = float.PositiveInfinity;
            assemblyMenu.OpenPartsFromHand(GetPartsPose(palmPosition));
        }
    }

    private Pose GetPartsPose(Vector3 position)
    {
        var towardMenu = Vector3.ProjectOnPlane(position - view.position, Vector3.up);
        if (towardMenu.sqrMagnitude < 0.0025f)
            towardMenu = Vector3.ProjectOnPlane(view.forward, Vector3.up);
        var facing = Quaternion.LookRotation(towardMenu.normalized, Vector3.up);
        return new Pose(position + Vector3.up * 0.17f + facing * Vector3.forward * 0.09f, facing);
    }

    private void ApplyPartsPose(Pose pose) => partsMenu.transform.SetPositionAndRotation(pose.position, pose.rotation);

    private void ClosePartsMenu()
    {
        if (assemblyMenu != null)
            assemblyMenu.ClosePartsFromHand();
        else if (partsMenu != null)
            partsMenu.SetActive(false);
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
        hand.PalmDownSince = float.PositiveInfinity;
        hand.PalmLatched = false;
        hand.LastAimAt = float.NegativeInfinity;
        hand.Fist = false;
        hand.GripTarget = null;
        if (hand.FarAttach.hasOffset)
            hand.FarAttach.ResetOffset();
        hand.LastTrackedAt = float.NegativeInfinity;
        hand.ReleaseSince = float.PositiveInfinity;
        StopRayQueries(hand, false);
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

        if (assemblyMenu != null)
            assemblyMenu.OpenSystemFromHand(GetPartsPose(left.ClapPalm));
        else
        {
            partsMenu.SetActive(false);
            systemMenu.SetActive(true);
        }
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
        if (panel == null)
            return;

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

    private float GetPalmUpAlignment(HandSample hand) =>
        TryPalmNormal(hand, out var normal)
            ? Vector3.Dot(trackingSpace.TransformDirection(normal), Vector3.up)
            : -1f;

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
    private sealed class HandSample : IXRSelectFilter
    {
        public XRRayInteractor Interactor;
        public XRDirectInteractor NearInteractor;
        public InteractionAttachController AttachController;
        public IInteractionAttachController FarAttach => AttachController;
        public PXR_Hand Model;
        public SphereCollider NearVolume;
        public LineRenderer Line;
        public Renderer Mesh;

        [System.NonSerialized] public HandType Type;
        [System.NonSerialized] public HandJointLocations Joints;
        [System.NonSerialized] public Vector3 AimOffset;
        [System.NonSerialized] public Quaternion AimRotation;
        [System.NonSerialized] public float LastAimAt = float.NegativeInfinity;
        [System.NonSerialized] public float PalmSince = float.PositiveInfinity;
        [System.NonSerialized] public float PalmDownSince = float.PositiveInfinity;
        [System.NonSerialized] public bool PalmLatched;
        [System.NonSerialized] public bool Triggering;
        [System.NonSerialized] public bool NearGrip;
        [System.NonSerialized] public bool FarGrip;
        [System.NonSerialized] public bool Fist;
        [System.NonSerialized] public XRGrabInteractable GripTarget;
        [System.NonSerialized] public bool GripIsNear;
        [System.NonSerialized] public bool GripAttempted;
        [System.NonSerialized] public LayerMask RayMask;
        [System.NonSerialized] public bool RayQueriesStopped;
        [System.NonSerialized] public float LastTrackedAt = float.NegativeInfinity;
        [System.NonSerialized] public float ReleaseSince = float.PositiveInfinity;

        public bool canProcess => true;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) =>
            ReferenceEquals(GripTarget, interactable)
            && ReferenceEquals(GripIsNear ? (IXRSelectInteractor)NearInteractor : Interactor, interactor);
        [System.NonSerialized] public float PeakGripBend;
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
