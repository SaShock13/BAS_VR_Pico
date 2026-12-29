using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class FlightMenuView : MonoBehaviour
{
    [SerializeField] private TMP_Text pauseLabel;
    [SerializeField] private string resumeText = "Продолжить";
    [SerializeField] private Button settingsButton, modesButton, restartButton;
    [SerializeField] private Button hudSettingsButton, settingsBackButton, hudBackButton, modesBackButton;
    [SerializeField] private Toggle fpvToggle;
    [SerializeField] private Toggle[] hudToggles;
    [SerializeField] private Button[] modeButtons;
    [SerializeField] private GameObject[] _mainButtons;
    [SerializeField] private RectTransform _hudPage;
    [SerializeField] private RectTransform _settingsPage;
    [SerializeField] private RectTransform _modePage;
    [SerializeField] private RectTransform _developerPage;
    [SerializeField] private RectTransform _missionPage;
    [SerializeField] private RectTransform _tutorialPage;
    [SerializeField] private Button developerButton, developerBackButton;
    [SerializeField] private Toggle acceleratedBatteryToggle;
    [SerializeField, Min(0f)] private float menuDistance = 1.45f;
    [SerializeField, Min(0.001f)] private float menuScale = 0.055f;

    private IEventBus _bus;
    private IDisposable _pauseSubscription;
    private IDisposable _crashSubscription;
    private bool _crashed;
    private bool _resultReady;
    private Camera _playerCamera;
    private string _flightScenePath;
    private ConfirmationView _confirmation;

    [Inject]
    public void Construct(IEventBus bus)
    {
        _bus = bus;
        _pauseSubscription = bus.Subscribe<PauseStateChangedEvent>(e =>
        {
            if (e.PausedState != AppState.Flight || _crashed) return;
            if (e.IsPaused)
            {
                LocalizedGameText.Set(pauseLabel, resumeText);
                PlaceInFrontOfCamera();
            }
            gameObject.SetActive(e.IsPaused);
        });
        _crashSubscription = bus.Subscribe<FlightEndedEvent>(ShowFlightResult);
    }

    private async void ShowFlightResult(FlightEndedEvent result)
    {
        if (_crashed) return;
        _crashed = true;
        if (result.PanelDelay > 0f)
        {
            try { await Awaitable.WaitForSecondsAsync(result.PanelDelay, destroyCancellationToken); }
            catch (OperationCanceledException) { return; }
        }
        result.PreparePanel?.Invoke();
        _confirmation?.Cancel();
        LocalizedGameText.Set(pauseLabel, result.Message);
        var statusButton = pauseLabel.GetComponentInParent<Button>(true);
        if (statusButton != null)
            statusButton.interactable = false;
        if (result.Result != null)
        {
            foreach (var action in _mainButtons)
                if (action.TryGetComponent<Button>(out var button) && IsCrashAction(action))
                    SetRowPosition(button, button == statusButton ? 175f : button == restartButton ? -175f : 285f);
            CreateRecordsLabel(result);
        }
        ShowPage(null);
        _resultReady = true;
        ShowResultPanel();
    }

    private static void SetRowPosition(Button button, float y)
    {
        var rect = (RectTransform)button.transform;
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
    }

    private void CreateRecordsLabel(FlightEndedEvent outcome)
    {
        var canvas = GetComponentInChildren<Canvas>(true);
        var label = new GameObject("Flight results", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        label.transform.SetParent(canvas.transform, false);
        label.rectTransform.sizeDelta = new Vector2(780f, 230f);
        label.rectTransform.anchoredPosition = Vector2.zero;
        label.font = pauseLabel.font;
        label.fontSize = 27f;
        label.color = pauseLabel.color;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        LocalizedGameText.Set(label, FormatRecords(outcome));
    }

    private static string FormatRecords(FlightEndedEvent outcome)
    {
        var text = new StringBuilder("Ваш результат  ");
        AppendTime(text, outcome.Result.Milliseconds);
        text.Append("\n<b>Лучшие 5</b>");
        for (int i = 0; i < outcome.Records.Length; i++)
        {
            var entry = outcome.Records[i];
            bool current = ReferenceEquals(entry, outcome.Result);
            var name = (entry.DroneName ?? "Дрон без имени").Replace('\r', ' ').Replace('\n', ' ')
                .Replace('<', '‹').Replace('>', '›');
            if (name.Length > 28) name = name.Substring(0, 27) + "…";
            text.Append('\n');
            if (current) text.Append("<color=#FFD66B><b>");
            text.Append(i + 1).Append(".  ").Append(name).Append("  ");
            AppendTime(text, entry.Milliseconds);
            if (current) text.Append("  ◀</b></color>");
        }
        return text.ToString();
    }

    private static void AppendTime(StringBuilder text, int milliseconds)
    {
        text.Append((milliseconds / 60000).ToString("00")).Append(':')
            .Append((milliseconds / 1000 % 60).ToString("00")).Append('.')
            .Append((milliseconds % 1000).ToString("000"));
    }

    public void TogglePause()
    {
        if (_resultReady) ShowResultPanel();
        else if (!_crashed) _bus.Publish(new ToggleFlightPauseRequest());
    }

    private void ShowResultPanel()
    {
        PlaceInFrontOfCamera();
        gameObject.SetActive(true);
    }
    public void ReturnToAssembly() => _bus.Publish(new ReturnToAssemblyRequest());
    public void OpenMissions()
    {
        if (!_crashed && _missionPage != null) ShowPage(_missionPage);
    }
    public void CloseMissions() => ShowPage(null);
    public void OpenTutorials() { if (!_crashed && _tutorialPage != null) ShowPage(_tutorialPage); }
    public void CloseTutorials() => ShowPage(null);
    public void StartTutorial()
    {
        OpenTutorials();
    }

    private void PlaceInFrontOfCamera()
    {
        var origin = GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
        if (origin != null) _playerCamera = origin.Camera;
        var camera = _playerCamera != null ? _playerCamera : Camera.main;
        if (camera == null) return;
        transform.SetParent(null, false);
        var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();
        transform.SetPositionAndRotation(camera.transform.position + forward * menuDistance,
            Quaternion.LookRotation(forward, Vector3.up));
        transform.localScale = Vector3.one * menuScale;
        var group = GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.interactable = true;
            group.blocksRaycasts = true;
        }
        GetComponentInChildren<Canvas>(true).worldCamera = camera;
    }

    private void Start()
    {
        _flightScenePath = gameObject.scene.path;
        settingsButton.onClick.AddListener(() => ShowPage(_settingsPage));
        modesButton.onClick.AddListener(() => ShowPage(_modePage));
        restartButton.onClick.AddListener(() =>
            _bus.Publish(new RestartFlightRequest { ScenePath = _flightScenePath }));
        hudSettingsButton.onClick.AddListener(() => ShowPage(_hudPage));
        settingsBackButton.onClick.AddListener(() => ShowPage(null));
        hudBackButton.onClick.AddListener(() => ShowPage(_settingsPage));
        modesBackButton.onClick.AddListener(() => ShowPage(_settingsPage));
        if (_developerPage != null)
        {
            developerButton.onClick.AddListener(() => ShowPage(_developerPage));
            developerBackButton.onClick.AddListener(() => ShowPage(_settingsPage));
            acceleratedBatteryToggle.SetIsOnWithoutNotify(FlightSession.AcceleratedBatteryDischarge);
            acceleratedBatteryToggle.onValueChanged.AddListener(value => FlightSession.AcceleratedBatteryDischarge = value);
        }
        _confirmation = GetComponentInChildren<ConfirmationView>(true);
        if (_confirmation != null)
            _confirmation.VisibilityChanged += ShowConfirmation;

        fpvToggle.SetIsOnWithoutNotify(FlightSession.DroneFirstPersonEnabled);
        fpvToggle.onValueChanged.AddListener(value => FlightSession.DroneFirstPersonEnabled = value);

        for (int i = 0; i < hudToggles.Length; i++)
        {
            int index = i;
            hudToggles[i].SetIsOnWithoutNotify(FlightSession.IsHudFieldVisible(index));
            hudToggles[i].onValueChanged.AddListener(value => FlightSession.SetHudFieldVisible(index, value));
        }

        for (int i = 0; i < modeButtons.Length; i++)
        {
            var mode = (FlightControlMode)i;
            modeButtons[i].onClick.AddListener(() =>
            {
                DroneDebugInput.SelectControlMode(mode);
                ShowPage(_settingsPage);
            });
        }

        ShowPage(null);
    }

    private void OnDisable() => ShowPage(null);

    private void OnApplicationFocus(bool focused)
    {
        if (focused) RecenterAfterResume();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) RecenterAfterResume();
    }

    private async void RecenterAfterResume()
    {
        if (!isActiveAndEnabled) return;
        await Awaitable.NextFrameAsync();
        if (this != null && isActiveAndEnabled) PlaceInFrontOfCamera();
    }

    private void ShowPage(RectTransform page)
    {
        SetMainButtonsVisible(page == null);

        _settingsPage.gameObject.SetActive(page == _settingsPage);
        _hudPage.gameObject.SetActive(page == _hudPage);
        _modePage.gameObject.SetActive(page == _modePage);
        if (_developerPage != null) _developerPage.gameObject.SetActive(page == _developerPage);
        if (_missionPage != null) _missionPage.gameObject.SetActive(page == _missionPage);
        if (_tutorialPage != null) _tutorialPage.gameObject.SetActive(page == _tutorialPage);
    }

    private void ShowConfirmation(bool visible) => SetMainButtonsVisible(!visible);

    private void SetMainButtonsVisible(bool visible)
    {
        foreach (var button in _mainButtons)
            button.SetActive(visible && (!_crashed || IsCrashAction(button)));
        if (_tutorialPage != null)
        {
            var tutorial = _tutorialPage.GetComponentInChildren<TutorialMenuView>(true);
            if (tutorial != null) tutorial.SetMissionEntryAllowed(visible && !_crashed);
        }
    }

    private bool IsCrashAction(GameObject action)
    {
        if (action == restartButton.gameObject) return true;
        if (pauseLabel.transform.IsChildOf(action.transform)) return true;
        if (!action.TryGetComponent<Button>(out var button)) return false;
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            if (button.onClick.GetPersistentMethodName(i) == nameof(ReturnToAssembly)) return true;
        return false;
    }

    private void OnDestroy()
    {
        if (_confirmation != null)
            _confirmation.VisibilityChanged -= ShowConfirmation;
        _pauseSubscription?.Dispose();
        _crashSubscription?.Dispose();
    }
}
