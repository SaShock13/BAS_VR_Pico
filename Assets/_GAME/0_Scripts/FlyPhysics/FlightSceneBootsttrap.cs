using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Zenject;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using System;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;

public class FlightSceneBootsttrap : MonoBehaviour
{
    private enum FlightView { Player, FirstPerson, ThirdPerson }

    [SerializeField] private FlightController _flightController;
    [SerializeField] private DroneDebugInput _input;
    [SerializeField] private AudioClip droneEngineSound;
    private FlightMotorEffects _motorEffects;
    [SerializeField] private ArcadeFlightSettings arcadeFlightSettings;
    [SerializeField] private FlightDamageRules damageRules = new();
    [SerializeField, Min(0f)] private float crashPanelDelay = 5f;
    [SerializeField] private FlightEnvironmentCatalog environmentCatalog;
    [SerializeField] private Transform playerRoot;
    [SerializeField] private GameObject pilotPrefab;
    private GameObject _pilotVisual;
    private LineRenderer[] _controllerRays;
    [SerializeField] private MissionController missionController;
    [SerializeField] private SceneMissionBinder missionBinder;
    [SerializeField] private MissionDefinition flightTutorial;
    [Inject] private FlightTutorialService _tutorial;
    private Coroutine _tutorialStartup;
    [SerializeField, Min(0f)] private float thirdPersonDampingSeconds = 0.18f;
    private Clean_AssemblySystem _assemblySystem;
    private ElectricalWirePresentation _wirePresentation;
    private DronePhysicsStatsBuilder _physicsBuilder;
    private INotificationService _notifications;
    private IEventBus _events;
    [Inject] private FlightWinchService _winchService;
    [Inject(Optional = true)] private SFXLibrary _sfxLibrary;
    private bool _restoringUiInput;
    private bool _applicationPaused;
    private bool _flightCrashed;
    private float? _batteryRundownPower;
    private BatteryPhysicsData _flightBattery;
    private Action _batteryDepleted;
    private FlightView _view;
    private Transform _viewDrone;
    private Cargo _missionCargo;
    private Camera _playerCamera;
    private Camera _droneCamera;
    private AudioListener _playerListener;
    private AudioListener _droneListener;
    private IRenderDistanceSettings _renderDistanceSettings;
    private IDroneCameraSettings _droneCameraSettings;
    private bool _playerCameraWasEnabled;
    private Vector3 _firstPersonOffset;
    private Vector3 _thirdPersonOffset;
    private Quaternion _thirdPersonHeading;
    private Quaternion _thirdPersonBaseRotation;
    private Quaternion _neutralHeadRotation;
    private readonly List<Canvas> _flightCanvases = new();
    private ToastNotificationView _toastView;
    private FlightHud _hud;
    private Transform _fpvController;
    private Transform _leftModelStick;
    private Transform _rightModelStick;
    private Quaternion _leftStickRest;
    private Quaternion _rightStickRest;
    private Transform _heldController, _leftHand, _rightHand;
    private Transform _heldLeftStick, _heldRightStick;
    private GameObject _leftHandVisual, _rightHandVisual;
    private RenderTexture _fpvFeed;
    private Camera _feedCamera;
    private RectTransform _heldScreen;
    [Header("Held FPV Controller")]
    [SerializeField] private Vector3 heldControllerRotation = new Vector3(0f, 180f, 0f);
    [SerializeField] private Vector3 heldScreenPosition = new Vector3(-0.105f, 0.2255f, 0.1f);
    [SerializeField] private Vector3 heldScreenRotation = new Vector3(90f, 0f, 180f);
    [SerializeField] private Vector2 heldScreenSize = new Vector2(320f, 180f);
    private const int PlayerOnlyPresentationLayer = 31;
    private const int FeedHudLayer = 30;
    private const int PilotVisualLayer = 29;

    [Header("FPV Vignette")]
    [SerializeField, Range(0.15f, 0.95f)] private float vignetteClearRadius = 0.56f;
    [SerializeField, Range(0f, 1f)] private float vignetteOpacity = 1f;
    [SerializeField, Range(0.7f, 1.6f), Tooltip("Higher values bring the dark border inward.")]
    private float vignetteScale = 1.15f;
    private const string VignetteRadiusKey = "Flight.FpvVignetteClearRadius";
    private float _previewedVignetteRadius = 0.56f;
    private Vector2 _previewedVignetteAppearance;

    [ContextMenu("Save FPV Vignette Size")]
    private void SaveVignetteSize()
    {
        PlayerPrefs.SetFloat(VignetteRadiusKey, vignetteClearRadius);
        PlayerPrefs.SetFloat("Flight.FpvVignetteOpacity", vignetteOpacity);
        PlayerPrefs.SetFloat("Flight.FpvVignetteScale", vignetteScale);
        PlayerPrefs.Save();
    }

    private void OnValidate()
    {
        if (_heldScreen == null) return;
        _heldScreen.localPosition = heldScreenPosition;
        _heldScreen.localRotation = Quaternion.Euler(heldScreenRotation);
        _heldScreen.sizeDelta = heldScreenSize;
    }
    private IDisposable _menuPauseSubscription;
    private IDisposable _tutorialPanelSubscription;
    private bool _tutorialPanelInteractive;
    private FlightView _viewBeforePause;
    private bool _menuPaused;

    private void OnDisable()
    {
        if (_missionCargo != null) _missionCargo.Broken -= OnCargoBroken;
        if (_tutorialStartup != null) StopCoroutine(_tutorialStartup);
        _tutorialStartup = null;
        _tutorial?.Unbind();
        if (missionController != null) missionController.TimedFlightEnded -= OnTimedFlightEnded;
        _motorEffects?.Stop();
        _input.ViewChangeRequested -= ChangeView;
        _input.WinchActionRequested -= RequestWinchAction;
        RestorePlayerView();
        _hud?.SetVisible(false);
    }

    private void OnEnable()
    {
        if (_missionCargo != null)
        {
            _missionCargo.Broken -= OnCargoBroken;
            _missionCargo.Broken += OnCargoBroken;
        }
        if (missionController != null) missionController.TimedFlightEnded += OnTimedFlightEnded;
        _input.ViewChangeRequested += ChangeView;
        _input.WinchActionRequested += RequestWinchAction;
        UpdatePilotVisibility();
        _hud?.SetVisible(_view != FlightView.Player || _feedCamera != null);
    }

    private void OnDestroy()
    {
        if (_flightBattery != null && _batteryDepleted != null)
            _flightBattery.Depleted -= _batteryDepleted;
        if (_pilotVisual != null) Destroy(_pilotVisual);
        _menuPauseSubscription?.Dispose();
        _tutorialPanelSubscription?.Dispose();
        _renderDistanceSettings?.UnregisterCamera(_droneCamera);
        _renderDistanceSettings?.UnregisterCamera(_feedCamera);
        if (_heldController != null) SetHeldControllerVisible(false);
        if (_fpvFeed != null) Destroy(_fpvFeed);
        _hud?.Destroy();
        if (_droneCamera != null) Destroy(_droneCamera.gameObject);
    }

    private void SetupFlightViews(Transform drone)
    {
        var origin = playerRoot.GetComponentInChildren<Unity.XR.CoreUtils.XROrigin>(true);
        if (origin == null || origin.Camera == null)
        {
            Debug.LogWarning("Flight views require an XR Origin with a camera.", this);
            return;
        }

        _playerCamera = origin.Camera;
        _playerListener = _playerCamera.GetComponent<AudioListener>();
        if (_playerListener == null) _playerListener = _playerCamera.gameObject.AddComponent<AudioListener>();
        _viewDrone = drone;

        // Project visual bounds onto the drone's forward axis so the camera clears different builds.
        var forward = drone.forward;
        float front = 0f;
        float rear = 0f;
        foreach (var renderer in drone.GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.enabled &&
                renderer.GetComponentInParent<DronePartView>()?.IsGeometryRendererEnabled(renderer) != true)
                continue;
            var bounds = renderer.bounds;
            float center = Vector3.Dot(bounds.center - drone.position, forward);
            float extent = Vector3.Dot(bounds.extents,
                new Vector3(Mathf.Abs(forward.x), Mathf.Abs(forward.y), Mathf.Abs(forward.z)));
            front = Mathf.Max(front, center + extent);
            rear = Mathf.Max(rear, extent - center);
        }

        _firstPersonOffset = new Vector3(0f, 0.12f, front + 0.2f);
        _thirdPersonOffset = new Vector3(0f, 0.55f, -rear - 1.7f);
        var cameraObject = new GameObject("Drone Camera");
        cameraObject.transform.SetParent(transform, false);
        _droneCamera = cameraObject.AddComponent<Camera>();
        _droneCamera.CopyFrom(_playerCamera);
        _playerCamera.cullingMask &= ~(1 << PilotVisualLayer);
        _droneCamera.cullingMask |= 1 << PilotVisualLayer;
        _droneCamera.cullingMask &= ~(1 << PlayerOnlyPresentationLayer);
        _playerCamera.cullingMask |= 1 << PlayerOnlyPresentationLayer;
        foreach (var tablet in playerRoot.GetComponentsInChildren<TabletMissionView>(true))
            foreach (var child in tablet.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PlayerOnlyPresentationLayer;
        _renderDistanceSettings?.RegisterCamera(_droneCamera);
        _droneCamera.enabled = false;
        _droneListener = cameraObject.AddComponent<AudioListener>();
        _droneListener.enabled = false;
        cameraObject.tag = "MainCamera";
        SetupFpvController();
        SetupHeldController(origin.transform);

        foreach (var root in gameObject.scene.GetRootGameObjects())
        {
            foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                if (canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == _playerCamera)
                    _flightCanvases.Add(canvas);

            if (_toastView == null) _toastView = root.GetComponentInChildren<ToastNotificationView>(true);
        }
    }

    private void ChangeView()
    {
        if (_menuPaused || _flightCrashed) return;
        AdvanceView();
    }

    private void RequestWinchAction()
    {
        if (!_menuPaused && !_tutorialPanelInteractive && !_flightCrashed && !_applicationPaused)
            _events?.Publish(new WinchActionRequest { Timestamp = DateTime.UtcNow });
    }

    private void AdvanceView()
    {
        var next = _view switch
        {
            FlightView.Player when FlightSession.DroneFirstPersonEnabled => FlightView.FirstPerson,
            FlightView.Player or FlightView.FirstPerson => FlightView.ThirdPerson,
            _ => FlightView.Player
        };
        SelectView(next);
    }

    private void SelectView(FlightView next)
    {
        if (next == FlightView.Player)
        {
            RestorePlayerView();
            return;
        }
        if (_viewDrone == null || _playerCamera == null || _droneCamera == null) return;
        _neutralHeadRotation = _playerCamera.transform.localRotation;
        if (_view == FlightView.Player)
        {
            SetHeldControllerVisible(false);
            _playerCameraWasEnabled = _playerCamera.enabled;
            _playerCamera.enabled = false;
            _playerListener.enabled = false;
            _droneListener.enabled = true;
            _droneCamera.enabled = true;
        }
        _view = next;
        UpdatePilotVisibility();
        _motorEffects?.SetFirstPerson(next == FlightView.FirstPerson);
        if (next == FlightView.ThirdPerson)
            _thirdPersonHeading = Quaternion.Euler(0f, _viewDrone.eulerAngles.y, 0f);
        UpdateDroneCameraPose(true);
        SetInterfaceCamera(_droneCamera);
        _hud?.SetView(_droneCamera, next == FlightView.FirstPerson
            ? FlightHud.View.FirstPerson : FlightHud.View.ThirdPerson);
        _hud?.SetVisible(true);
    }

    private void LateUpdate()
    {
        _motorEffects?.Refresh(_batteryRundownPower);
        if (_hud != null && _previewedVignetteRadius != vignetteClearRadius)
        {
            _previewedVignetteRadius = vignetteClearRadius;
            _hud.SetVignetteRadius(vignetteClearRadius);
        }
        var appearance = new Vector2(vignetteOpacity, vignetteScale);
        if (_hud != null && appearance != _previewedVignetteAppearance)
        {
            _previewedVignetteAppearance = appearance;
            _hud.SetVignetteAppearance(appearance.x, appearance.y);
        }
        if (_view != FlightView.Player)
        {
            if (_viewDrone == null) RestorePlayerView();
            else UpdateDroneCameraPose();
        }

        _hud?.Refresh();
        if (_hud != null && missionController != null)
        {
            _hud.SetMissionTime(missionController.RemainingFlightSeconds);
            var marker = missionController.WorldMarker;
            if (_view == FlightView.Player && _feedCamera != null && _feedCamera.enabled && marker != null)
                _hud.SetFeedMissionTarget(missionController.FlightTarget, marker.MarkerPosition);
        }
        if (_view == FlightView.Player && _heldController != null && _viewDrone != null && !_menuPaused && !_flightCrashed)
            UpdateHeldController();
    }

    private void SetupHeldController(Transform rig)
    {
        if (_fpvController == null) return;
        foreach (var child in rig.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "[Building Block] Left Controller") _leftHandVisual = child.gameObject;
            if (child.name == "[Building Block] Right Controller") _rightHandVisual = child.gameObject;
        }
        if (_leftHandVisual == null || _rightHandVisual == null) return;
        _leftHand = _leftHandVisual.transform.parent;
        _rightHand = _rightHandVisual.transform.parent;
        _heldController = Instantiate(_fpvController.gameObject, transform, false).transform;
        _heldController.localScale = Vector3.one * 0.24f;
        _heldLeftStick = _heldController.Find("Sphere001");
        _heldRightStick = _heldController.Find("Sphere002");

        _fpvFeed = new RenderTexture(512, 288, 16) { name = "Drone FPV Feed" };
        var feed = new GameObject("Drone FPV Feed Camera");
        feed.transform.SetParent(transform, false);
        _feedCamera = feed.AddComponent<Camera>();
        _feedCamera.CopyFrom(_droneCamera);
        _renderDistanceSettings?.RegisterCamera(_feedCamera);
        _feedCamera.stereoTargetEye = StereoTargetEyeMask.None;
        _feedCamera.targetTexture = _fpvFeed;
        _feedCamera.aspect = (float)_fpvFeed.width / _fpvFeed.height;
        _feedCamera.allowHDR = false;
        _feedCamera.allowMSAA = false;
        _feedCamera.cullingMask |= 1 << FeedHudLayer;
        _feedCamera.cullingMask |= 1 << PilotVisualLayer;
        _playerCamera.cullingMask &= ~(1 << FeedHudLayer);
        _droneCamera.cullingMask &= ~(1 << FeedHudLayer);
        _fpvFeed.Create();

        var screen = new GameObject("FPV Screen", typeof(RectTransform), typeof(Canvas));
        var rect = (RectTransform)screen.transform;
        _heldScreen = rect;
        rect.SetParent(_heldController, false);
        rect.localScale = Vector3.one * 0.002f;
        OnValidate();
        screen.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var display = new GameObject("Video", typeof(RectTransform)).AddComponent<UnityEngine.UI.RawImage>();
        display.rectTransform.SetParent(rect, false);
        display.rectTransform.anchorMin = Vector2.zero;
        display.rectTransform.anchorMax = Vector2.one;
        display.rectTransform.offsetMin = Vector2.zero;
        display.rectTransform.offsetMax = Vector2.zero;
        display.texture = _fpvFeed;
        display.raycastTarget = false;
        foreach (var child in _heldController.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PlayerOnlyPresentationLayer;
        SetHeldControllerVisible(true);
    }

    private void SetHeldControllerVisible(bool visible)
    {
        if (_heldController == null) return;
        _heldController.gameObject.SetActive(visible);
        _feedCamera.enabled = visible;
        UpdatePilotVisibility();
    }

    private void UpdateHeldController()
    {
        var aim = Quaternion.Slerp(_leftHand.rotation, _rightHand.rotation, 0.5f);
        var across = _rightHand.position - _leftHand.position;
        var forward = Vector3.Cross(across, aim * Vector3.up);
        var rotation = forward.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(forward, Vector3.Cross(forward, across))
            : aim;
        var midpoint = (_leftHand.position + _rightHand.position) * 0.5f;
        rotation *= Quaternion.Euler(heldControllerRotation);
        var gripCenter = Vector3.Scale(new Vector3(-0.105f, 0f, 0f), _heldController.localScale);
        _heldController.SetPositionAndRotation(midpoint - rotation * gripCenter, rotation);
        _feedCamera.transform.SetPositionAndRotation(
            _viewDrone.position + _viewDrone.rotation * _firstPersonOffset, _viewDrone.rotation);
        var input = _input.CurrentInput;
        MoveModelStick(_heldLeftStick, _rightStickRest, input.Yaw, -_input.Vertical);
        MoveModelStick(_heldRightStick, _leftStickRest, -input.Roll, -input.Pitch);
    }

    private void SetupFpvController()
    {
        var model = Resources.Load<GameObject>("FlightController/Контроллер_Whole_2");
        if (model == null) return;

        _fpvController = Instantiate(model, _droneCamera.transform, false).transform;
        _fpvController.localPosition = new Vector3(0.035f, -0.26f, 0.75f);
        _fpvController.localRotation = Quaternion.Euler(-58f, 0f, 0f);
        _fpvController.localScale = Vector3.one * 0.34f;
        foreach (var renderer in _fpvController.GetComponentsInChildren<MeshRenderer>())
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _leftModelStick = _fpvController.Find("Sphere002");
        _rightModelStick = _fpvController.Find("Sphere001");
        if (_leftModelStick != null) _leftStickRest = _leftModelStick.localRotation;
        if (_rightModelStick != null) _rightStickRest = _rightModelStick.localRotation;
        _fpvController.gameObject.SetActive(false);
    }

    private static void MoveModelStick(Transform stick, Quaternion rest, float horizontal, float vertical)
    {
        if (stick == null) return;
        var rotation = Quaternion.Euler(vertical * 20f, 0f, -horizontal * 20f) * rest;
        if (stick.localRotation != rotation) stick.localRotation = rotation;
    }

    private void UpdateDroneCameraPose(bool snap = false)
    {
        var cameraTransform = _droneCamera.transform;
        var headLook = _droneCameraSettings != null && _droneCameraSettings.Locked
            ? Quaternion.identity
            : Quaternion.Inverse(_neutralHeadRotation) * _playerCamera.transform.localRotation;
        if (_view == FlightView.FirstPerson)
        {
            cameraTransform.SetPositionAndRotation(
                _viewDrone.position + _viewDrone.rotation * _firstPersonOffset, _viewDrone.rotation * headLook);
            return;
        }

        var forward = Vector3.ProjectOnPlane(_viewDrone.forward, Vector3.up);
        if (forward.sqrMagnitude > 0.0001f)
            _thirdPersonHeading = Quaternion.LookRotation(forward, Vector3.up);

        float blend = snap || thirdPersonDampingSeconds <= 0f
            ? 1f
            : 1f - Mathf.Exp(-Time.deltaTime / thirdPersonDampingSeconds);
        var targetPosition = _viewDrone.position + _thirdPersonHeading * _thirdPersonOffset;
        _thirdPersonBaseRotation = snap ? _thirdPersonHeading :
            Quaternion.Slerp(_thirdPersonBaseRotation, _thirdPersonHeading, blend);
        cameraTransform.SetPositionAndRotation(
            Vector3.Lerp(cameraTransform.position, targetPosition, blend),
            _thirdPersonBaseRotation * headLook);
    }

    private void SetInterfaceCamera(Camera camera)
    {
        foreach (var canvas in _flightCanvases)
            if (canvas != null) canvas.worldCamera = camera;

        if (_toastView != null) _toastView.SetViewer(camera);
        _events?.Publish(new TutorialViewerChangedEvent { Viewer = camera });
    }

    private void RestorePlayerView()
    {
        if (_view == FlightView.Player)
        {
            UpdatePilotVisibility();
            return;
        }
        if (_droneListener != null) _droneListener.enabled = false;
        if (_playerListener != null) _playerListener.enabled = true;
        _motorEffects?.SetFirstPerson(false);
        if (_droneCamera != null) _droneCamera.enabled = false;
        if (_fpvController != null) _fpvController.gameObject.SetActive(false);
        if (_playerCamera != null)
        {
            _playerCamera.enabled = _playerCameraWasEnabled;
            SetInterfaceCamera(_playerCamera);
            SetPlayerHud();
        }
        _view = FlightView.Player;
        SetHeldControllerVisible(!_menuPaused);
    }

    [Inject]
    public void ConstructRenderDistance(IRenderDistanceSettings settings) => _renderDistanceSettings = settings;

    [Inject]
    public void ConstructDroneCameraSettings(IDroneCameraSettings settings) => _droneCameraSettings = settings;

    [Inject]
    public void Construct(Clean_AssemblySystem assemblySystem, DronePhysicsStatsBuilder physicsBuilder,
        INotificationService notifications, IEventBus events, ElectricalWirePresentation wirePresentation)
    {
        _assemblySystem = assemblySystem;
        _physicsBuilder = physicsBuilder;
        _notifications = notifications;
        _events = events;
        _wirePresentation = wirePresentation;
        _menuPauseSubscription = events.Subscribe<PauseStateChangedEvent>(OnFlightPauseChanged);
        _tutorialPanelSubscription = events.Subscribe<TutorialPanelInteractionChangedEvent>(e =>
        {
            _tutorialPanelInteractive = e.Interactive;
            SetControllerRaysVisible(_menuPaused || _tutorialPanelInteractive || _flightCrashed);
        });
    }

    private void OnFlightPauseChanged(PauseStateChangedEvent state)
    {
        if (_flightCrashed || state.PausedState != AppState.Flight || state.IsPaused == _menuPaused) return;
        _menuPaused = state.IsPaused;
        SetControllerRaysVisible(_menuPaused || _tutorialPanelInteractive);
        SetHeldControllerVisible(!state.IsPaused && _view == FlightView.Player);
        if (_menuPaused)
        {
            _viewBeforePause = _view;
            RestorePlayerView();
        }
        else if (_viewBeforePause != FlightView.Player)
        {
            SelectView(_viewBeforePause == FlightView.FirstPerson && !FlightSession.DroneFirstPersonEnabled
                ? FlightView.ThirdPerson : _viewBeforePause);
        }
    }

    private void OnApplicationPause(bool paused)
    {
        _applicationPaused = paused;
        if (!paused) RestoreUiInputAfterResume();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) RestoreUiInputAfterResume();
    }

    private async void RestoreUiInputAfterResume()
    {
        if (_restoringUiInput || _applicationPaused || playerRoot == null) return;
        _restoringUiInput = true;
        await Awaitable.NextFrameAsync();
        if (this == null) return;
        _restoringUiInput = false;
        if (!isActiveAndEnabled || _applicationPaused || playerRoot == null) return;

        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        foreach (var ray in playerRoot.GetComponentsInChildren<XRRayInteractor>())
        {
            if (!ray.isActiveAndEnabled || !ray.enableUIInteraction) continue;
            ray.enableUIInteraction = false;
            ray.enableUIInteraction = true;
        }
        foreach (var nearFar in playerRoot.GetComponentsInChildren<NearFarInteractor>())
        {
            if (!nearFar.isActiveAndEnabled || !nearFar.enableUIInteraction) continue;
            nearFar.enableUIInteraction = false;
            nearFar.enableUIInteraction = true;
        }
    }

    private void SetControllerRaysVisible(bool visible)
    {
        if (_controllerRays == null) return;
        foreach (var ray in _controllerRays)
            if (ray != null) ray.forceRenderingOff = !visible;
    }

    private async void Start()
    {
        _controllerRays = playerRoot.GetComponentsInChildren<LineRenderer>(true);
        SetControllerRaysVisible(_menuPaused || _tutorialPanelInteractive);
        _flightController.enabled = false;
        try
        {
            var environment = await LoadEnvironment();
            if (this == null) return;
            playerRoot.SetPositionAndRotation(environment.playerSpawn.position, environment.playerSpawn.rotation);
            SetupPilotVisual();
            if (FlightSession.Drone != null)
                await SpawnDrone(environment, environment.GetDroneGroundPose());
        }
        catch (Exception exception)
        {
            if (this == null) return;
            Debug.LogException(exception);
            // A failed load must not strand the player in an empty scene.
            SceneManager.LoadSceneAsync(MenuNavigationService.ConstructorSceneName, LoadSceneMode.Single);
        }
    }

    private void SetupPilotVisual()
    {
        if (pilotPrefab == null || _pilotVisual != null) return;

        _pilotVisual = Instantiate(pilotPrefab, playerRoot, false);
        // The prefab was saved from the constructor scene with a world-space offset.
        _pilotVisual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var child in _pilotVisual.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PilotVisualLayer;
        foreach (var animator in _pilotVisual.GetComponentsInChildren<Animator>(true))
            animator.applyRootMotion = false;
        UpdatePilotVisibility();
    }

    private void UpdatePilotVisibility()
    {
        bool visible = isActiveAndEnabled &&
            (_view != FlightView.Player || (_feedCamera != null && _feedCamera.enabled));
        if (_pilotVisual != null && _pilotVisual.activeSelf != visible)
            _pilotVisual.SetActive(visible);
    }

    private async Task<FlightEnvironmentContext> LoadEnvironment()
    {
        var entry = environmentCatalog.Find(FlightSession.EnvironmentId);
        if (entry == null && environmentCatalog.Environments.Count > 0) entry = environmentCatalog.Environments[0];
        if (entry == null) throw new InvalidOperationException("No flight environments configured.");
        var operation = SceneManager.LoadSceneAsync(entry.scenePath, LoadSceneMode.Additive);
        if (operation == null) throw new InvalidOperationException("Cannot load " + entry.scenePath);
        while (!operation.isDone) await Task.Yield();
        var scene = SceneManager.GetSceneByPath(entry.scenePath);
        if (this == null)
        {
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            throw new OperationCanceledException();
        }
        FlightEnvironmentContext context = null;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var candidate in root.GetComponentsInChildren<FlightEnvironmentContext>(true))
        {
            if (context != null) throw new InvalidOperationException("Multiple environment contexts in " + entry.scenePath);
            context = candidate;
        }
        if (context == null || context.playerSpawn == null || context.playerSpawn.gameObject.scene != scene)
            throw new InvalidOperationException("Environment needs a local PlayerSpawn: " + entry.scenePath);
        SceneManager.SetActiveScene(scene);
        if (LightmapSettings.lightProbes != null && LightmapSettings.lightProbes.count > 0)
            LightProbes.Tetrahedralize();
        return context;
    }

    private async Task SpawnDrone(FlightEnvironmentContext environment, Pose groundPose)
    {
        _wirePresentation.PrepareForFlight();
        var root = await _assemblySystem.SpawnAssembly(FlightSession.Drone, groundPose.position, true);
        if (this == null || root == null) return;
        root.rotation = groundPose.rotation;
        SceneManager.MoveGameObjectToScene(root.gameObject, gameObject.scene);
        var body = root.GetComponent<Rigidbody>();
        if (body != null) body.interpolation = RigidbodyInterpolation.Interpolate;
        var simulation = root.GetComponent<DronePhysicsSimulation>();
        if (simulation != null) simulation.enabled = false;
        root.GetComponent<DroneGrabEnvelope>()?.PrepareForFlight();
        foreach (var grab in root.GetComponentsInChildren<XRGrabInteractable>(true))
        { grab.enabled = false; Destroy(grab); }
        foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true))
            if (rb != body) Destroy(rb);
        // Let removed child bodies leave the physics world before starting the root body.
        await System.Threading.Tasks.Task.Yield();
        if (this == null || root == null) return;
        var views = root.GetComponentsInChildren<DronePartView>(true);
        BodyInteriorVisibility.Apply(views, _assemblySystem);
        if (body != null)
        {
            var damage = root.gameObject.AddComponent<FlightDamage>();
            damage.Initialize(body, damageRules, reason => CrashDrone(root, body, simulation, reason),
                views, _assemblySystem);
        }
        float spawnHeight = PlaceDroneOnGround(root, body, groundPose.position.y);
        SetupFlightViews(root.transform);
        foreach (var view in views)
        {
            var type = _assemblySystem.GetPartDomainState(view.InstanceId)?.Type;
            if ((type != PartType.Winch && type != PartType.RigidCargoGrabber) ||
                !view.TryGetComponent<WinchMount>(out var mount) || body == null) continue;
            var winch = root.gameObject.AddComponent<FlightWinch>();
            winch.Initialize(body, mount, environment.cargo);
            _winchService.Bind(winch);
            break;
        }
        var propellers = new List<DronePartView>();
        foreach (var view in views)
            if (_assemblySystem.GetPartDomainState(view.InstanceId)?.Type == PartType.Propeller)
                propellers.Add(view);
        _motorEffects = new FlightMotorEffects(root.transform, _input, droneEngineSound, propellers);
        _tutorial.Configure(flightTutorial, missionController, missionBinder, _input, body, spawnHeight);
        if (FlightSession.Mission != null && !_tutorial.AutoStartPending)
        {
            if (environment.missionStart == null)
                throw new InvalidOperationException("The flight environment has no mission start zone.");
            missionBinder.BindFlightEnvironment(environment);
            var mission = FlightSession.Mission;
            _missionCargo = mission.Steps.Exists(step => step is PickUpCargoStepData || step is DeliverCargoStepData)
                ? environment.cargo : null;
            if (_missionCargo != null) _missionCargo.Broken += OnCargoBroken;
            var runtime = MissionFactory.CreateRuntime(mission, missionBinder);
            missionController.ArmFlightMission(runtime, root.transform, environment.missionStart,
                environment.missionStartRadius);
            _notifications.Info("Подлетите к маркеру старта, чтобы начать миссию.", 5f);
        }
        var states = new List<PartDomainState>();
        var motors = new List<DronePartView>();
        foreach (var view in views)
        {
            var domain = _assemblySystem.GetPartDomainState(view.InstanceId);
            if (domain == null) continue;
            states.Add(domain);
            if (domain.Type == PartType.Motor) motors.Add(view);
        }
        var data = _physicsBuilder.Build(states, root);
        FlightSession.Physics = data;
        _flightBattery = data.Battery;
        if (_flightBattery != null)
        {
            _batteryDepleted = () => StartCoroutine(RunDownBattery(root, body, simulation));
            _flightBattery.Depleted += _batteryDepleted;
        }
        if (FlightSession.Mode == FlightMode.Arcade)
        {
            root.gameObject.AddComponent<ArcadeFlightController>().Initialize(body, _input, arcadeFlightSettings, data);
            SetupHud(body, data.Battery, spawnHeight);
            ScheduleFlightTutorial();
            return;
        }
        simulation.Initialize(data, motors, _input);
        simulation.enabled = true;
        _flightController.Initialize(_input, simulation, body);
        _flightController.enabled = true;
        SetupHud(body, data.Battery, spawnHeight);
        ScheduleFlightTutorial();
    }

    private void ScheduleFlightTutorial()
    {
        if (_tutorial.AutoStartPending)
            _tutorialStartup = StartCoroutine(StartFlightTutorialAfterDelay());
    }

    private System.Collections.IEnumerator StartFlightTutorialAfterDelay()
    {
        yield return new WaitForSeconds(5f);
        _tutorialStartup = null;
        if (!_flightCrashed && !_batteryRundownPower.HasValue) _tutorial.TryAutoStart();
    }

    private System.Collections.IEnumerator RunDownBattery(Transform drone, Rigidbody body, DronePhysicsSimulation simulation)
    {
        if (_flightCrashed || _batteryRundownPower.HasValue) yield break;

        const string reason = "Конец игры\nБатарея разряжена";
        const float duration = 1.5f;
        _batteryRundownPower = 1f;
        _motorEffects?.BeginRundown();
        _flightController.enabled = false;
        _input.enabled = false;
        if (simulation != null) simulation.enabled = false;
        float arcadeThrust = 0f;
        bool arcadeMode = drone.TryGetComponent<ArcadeFlightController>(out var arcade);
        if (arcadeMode)
        {
            arcadeThrust = arcade.LastThrust;
            arcade.enabled = false;
        }
        if (body != null) body.constraints = RigidbodyConstraints.None;
        missionController.FailFlightMission(reason);
        if (_view == FlightView.FirstPerson) SelectView(FlightView.ThirdPerson);

        var fixedStep = new WaitForFixedUpdate();
        float elapsed = 0f;
        while (body != null && elapsed < duration)
        {
            yield return fixedStep;
            if (body == null) break;
            elapsed += Time.fixedDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            float power = 1f - Mathf.SmoothStep(0f, 1f, progress);
            _batteryRundownPower = power;
            if (arcadeMode)
                body.AddForce(body.rotation * Vector3.up * (arcadeThrust * power), ForceMode.Acceleration);
            else if (simulation != null)
                simulation.ApplyResidualThrust(power);

            float phase = elapsed * 8f;
            var wobble = new Vector3(Mathf.Sin(phase), 0f, Mathf.Sin(phase * 1.3f));
            body.AddRelativeTorque(wobble * (3f * power), ForceMode.Acceleration);
        }

        _batteryRundownPower = null;
        if (drone != null) EndFlightControl(drone, body, simulation);
        else _flightCrashed = true;
        _events.Publish(new FlightEndedEvent(reason, crashPanelDelay, preparePanel: PrepareEndPanel));
    }

    private void CrashDrone(Transform drone, Rigidbody body, DronePhysicsSimulation simulation, string reason)
    {
        if (_flightCrashed || _batteryRundownPower.HasValue) return;
        EndFlightControl(drone, body, simulation, fadeMotorSound: true);
        missionController.FailFlightMission(reason);
        if (crashPanelDelay > 0f && _view != FlightView.ThirdPerson)
            SelectView(FlightView.ThirdPerson);
        _events.Publish(new FlightEndedEvent(reason, crashPanelDelay, preparePanel: PrepareEndPanel));
    }

    private void OnCargoBroken(Cargo cargo)
    {
        if (cargo != _missionCargo || _viewDrone == null ||
            missionController.State == MissionState.Completed) return;
        CrashDrone(_viewDrone, _viewDrone.GetComponent<Rigidbody>(),
            _viewDrone.GetComponent<DronePhysicsSimulation>(),
            "Миссия провалена\nГруз разрушен сильным ударом");
    }

    private void OnTimedFlightEnded(bool completed, float seconds)
    {
        if (_flightCrashed || _batteryRundownPower.HasValue || _viewDrone == null) return;
        _tutorial.EndFlight();
        if (completed)
        {
            if (_viewDrone.TryGetComponent<FlightDamage>(out var damage)) damage.Disarm();
            if (_flightBattery != null && _batteryDepleted != null)
                _flightBattery.Depleted -= _batteryDepleted;
            StartCoroutine(CompleteFlightAfterDelay(seconds));
            return;
        }
        FinishTimedFlight(false, seconds);
    }

    private System.Collections.IEnumerator CompleteFlightAfterDelay(float seconds)
    {
        yield return new WaitForSeconds(3f);
        if (_flightCrashed || _viewDrone == null) yield break;

        var mission = FlightSession.Mission;
        if (mission != null && mission.PlayCompletionSound)
        {
            _events.Publish(new PlaySFXRequest { SFXId = mission.CompletionSound, Volume = 1f });
            float duration = GetCompletionSoundDuration(mission.CompletionSound);
            if (duration > 0f) yield return new WaitForSeconds(duration);
        }

        if (!_flightCrashed && _viewDrone != null) FinishTimedFlight(true, seconds);
    }

    private float GetCompletionSoundDuration(SFXId id)
    {
        if (_sfxLibrary == null || !_sfxLibrary.TryGet(id, out var entry) || entry.Clips == null)
            return 0f;

        float duration = 0f;
        foreach (var clip in entry.Clips)
            if (clip != null) duration = Mathf.Max(duration, clip.length);
        return duration / Mathf.Max(0.01f, Mathf.Min(entry.PitchRange.x, entry.PitchRange.y));
    }

    private void FinishTimedFlight(bool completed, float seconds)
    {
        if (_flightCrashed || _viewDrone == null) return;
        var body = _viewDrone.GetComponent<Rigidbody>();
        EndFlightControl(_viewDrone, body,
            _viewDrone.GetComponent<DronePhysicsSimulation>());
        PrepareEndPanel();
        if (_viewDrone.TryGetComponent<FlightDamage>(out var damage)) damage.Disarm();
        if (body != null) body.isKinematic = true;
        if (!completed)
        {
            _events.Publish(new FlightEndedEvent("Время вышло"));
            return;
        }
        var records = FlightRecords.Save(FlightSession.Mission.MissionId, FlightSession.DroneName,
            seconds, out var result);
        _events.Publish(new FlightEndedEvent("Маршрут пройден", records: records, result: result));
    }

    private void EndFlightControl(Transform drone, Rigidbody body, DronePhysicsSimulation simulation, bool fadeMotorSound = false)
    {
        if (drone.TryGetComponent<FlightWinch>(out var winch)) winch.enabled = false;
        _flightCrashed = true;
        if (_flightBattery != null) _flightBattery.CurrentDraw = 0f;
        _flightController.enabled = false;
        if (simulation != null)
        {
            simulation.SetMotorsRunning(false);
            simulation.enabled = false;
        }
        if (drone.TryGetComponent<ArcadeFlightController>(out var arcade)) arcade.enabled = false;
        if (body != null)
        {
            body.constraints = RigidbodyConstraints.None;
            body.useGravity = true;
        }
        _input.enabled = false;
        if (fadeMotorSound) _motorEffects?.FadeOut(1.2f);
        else _motorEffects?.Stop();
    }

    private void PrepareEndPanel()
    {
        RestorePlayerView();
        SetHeldControllerVisible(false);
        SetControllerRaysVisible(true);
        RestoreUiInputAfterResume();
    }

    private static float PlaceDroneOnGround(Transform root, Rigidbody body, float groundHeight)
    {
        // Bounds must reflect the assembled parts, final heading and restored flight collider.
        Physics.SyncTransforms();
        float lowest = float.PositiveInfinity;
        foreach (var collider in root.GetComponentsInChildren<Collider>())
        {
            if (collider.enabled && !collider.isTrigger)
                lowest = Mathf.Min(lowest, collider.bounds.min.y);
        }

        var position = root.position;
        if (!float.IsPositiveInfinity(lowest))
            position.y += groundHeight - lowest + 0.005f;
        root.position = position;
        if (body != null) body.position = position;
        return position.y;
    }

    private void SetupHud(Rigidbody body, BatteryPhysicsData battery, float spawnHeight)
    {
        if (_playerCamera == null || body == null) return;
        _hud = new FlightHud(body, battery, spawnHeight, _input, missionController?.WorldMarker);
        vignetteClearRadius = Mathf.Clamp(PlayerPrefs.GetFloat(VignetteRadiusKey, vignetteClearRadius), 0.15f, 0.95f);
        _previewedVignetteRadius = 0.56f;
        vignetteOpacity = Mathf.Clamp01(PlayerPrefs.GetFloat("Flight.FpvVignetteOpacity", vignetteOpacity));
        vignetteScale = Mathf.Clamp(PlayerPrefs.GetFloat("Flight.FpvVignetteScale", vignetteScale), 0.7f, 1.6f);
        _previewedVignetteAppearance = new Vector2(vignetteOpacity, vignetteScale);
        _hud.SetVignetteAppearance(vignetteOpacity, vignetteScale);
        SetPlayerHud();
    }

    private void SetPlayerHud()
    {
        if (_hud == null) return;
        if (_feedCamera != null) _hud.SetView(_feedCamera, FlightHud.View.FirstPerson, FeedHudLayer);
        else _hud.SetView(_playerCamera, FlightHud.View.Player);
        _hud.SetVisible(isActiveAndEnabled);
    }
}
