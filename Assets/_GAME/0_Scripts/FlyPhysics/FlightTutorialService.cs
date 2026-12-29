using System;
using UnityEngine;
using Zenject;

public sealed class StartFlightTutorialRequest : IAppEvent
{
    public string EventId => nameof(StartFlightTutorialRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class FlightTutorialTelemetry
{
    public readonly DroneDebugInput Input;
    public readonly Rigidbody Body;
    public readonly float LaunchHeight;

    public FlightTutorialTelemetry(DroneDebugInput input, Rigidbody body, float launchHeight)
    { Input = input; Body = body; LaunchHeight = launchHeight; }
}

public sealed class FlightTutorialService : IInitializable, IDisposable
{
    public const string SeenKey = "Flight.TutorialStarted.v1";
    private readonly IEventBus _events;
    private IDisposable _startSubscription, _pauseSubscription, _endedSubscription;
    private MissionDefinition _definition;
    private MissionController _controller;
    private SceneMissionBinder _binder;
    private FlightTutorialTelemetry _telemetry;
    private bool _paused, _ended;
    public bool AutoStartPending { get; private set; }
    public bool CanStart => !_ended && _definition != null && _controller != null && _binder != null &&
        _telemetry?.Body != null && _telemetry.Input != null && _telemetry.Input.isActiveAndEnabled;

    public FlightTutorialService(IEventBus events) => _events = events;

    public void Initialize()
    {
        _startSubscription = _events.Subscribe<StartFlightTutorialRequest>(_ => StartTutorial());
        _pauseSubscription = _events.Subscribe<PauseStateChangedEvent>(e =>
        {
            if (e.PausedState == AppState.Flight) _paused = e.IsPaused;
        });
        _endedSubscription = _events.Subscribe<FlightEndedEvent>(_ => EndFlight());
    }

    public void Configure(MissionDefinition definition, MissionController controller,
        SceneMissionBinder binder, DroneDebugInput input, Rigidbody body, float launchHeight)
    {
        _definition = definition;
        _controller = controller;
        _binder = binder;
        _telemetry = new FlightTutorialTelemetry(input, body, launchHeight);
        _binder.FlightTutorial = _telemetry;
        _ended = false;
        bool explicitlyRequested = TutorialSession.Pending == TutorialKind.Flight;
        if (explicitlyRequested) TutorialSession.Pending = null;
        AutoStartPending = definition != null && (explicitlyRequested ||
            (!FlightSession.FreeFlightSelected && !FlightSession.SkipTutorialAutoStart && PlayerPrefs.GetInt(SeenKey, 0) == 0));
        FlightSession.SkipTutorialAutoStart = false;
    }

    public void TryAutoStart()
    {
        if (AutoStartPending) StartTutorial();
    }

    public void CancelAutoStart() => AutoStartPending = false;

    public void SkipTutorialStep(MissionDefinition definition, int expectedStep)
    {
        if (!_ended && definition == _definition)
            _controller?.SkipTutorialStep(definition, expectedStep);
    }

    public void StopTutorial()
    {
        AutoStartPending = false;
        _controller?.StopMission();
    }

    public void EndFlight()
    {
        _ended = true;
        AutoStartPending = false;
    }

    private void StartTutorial()
    {
        if (_ended || _definition == null || _controller == null || _binder == null ||
            _telemetry?.Body == null || _telemetry.Input == null || !_telemetry.Input.isActiveAndEnabled)
            return;

        AutoStartPending = false;
        PlayerPrefs.SetInt(SeenKey, 1);
        PlayerPrefs.Save();
        // Training replaces the selected route and never produces a timed-flight result.
        FlightSession.Mission = null;
        FlightSession.FreeFlightSelected = false;
        DroneDebugInput.SelectControlMode(FlightControlMode.Angle);
        _controller.StartMission(MissionFactory.CreateRuntime(_definition, _binder));
        if (_paused) _events.Publish(new ToggleFlightPauseRequest());
    }

    public void Unbind()
    {
        AutoStartPending = false;
        if (_binder != null && ReferenceEquals(_binder.FlightTutorial, _telemetry))
            _binder.FlightTutorial = null;
        _telemetry = null;
        _definition = null;
        _controller = null;
        _binder = null;
    }

    public void Dispose()
    {
        _startSubscription?.Dispose();
        _pauseSubscription?.Dispose();
        _endedSubscription?.Dispose();
        Unbind();
    }
}
