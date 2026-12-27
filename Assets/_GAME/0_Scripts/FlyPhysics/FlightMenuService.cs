using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public sealed class ToggleFlightPauseRequest : IAppEvent
{
    public string EventId => nameof(ToggleFlightPauseRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class ReturnToAssemblyRequest : IAppEvent
{
    public string EventId => nameof(ReturnToAssemblyRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class RestartFlightRequest : IAppEvent
{
    public string EventId => nameof(RestartFlightRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string ScenePath { get; set; }
}

public sealed class StartFlightMissionRequest : IAppEvent
{
    public string EventId => nameof(StartFlightMissionRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string MissionId;
}

public sealed class FlightMenuService : IInitializable, IDisposable
{
    private readonly IEventBus _bus;
    private IDisposable _pauseSubscription, _returnSubscription;
    private IDisposable _restartSubscription;
    private IDisposable _crashSubscription;
    private IDisposable _missionSubscription;
    private IDisposable _tutorialTransition;
    private readonly FlightEnvironmentCatalog _catalog;
    private readonly Clean_AssemblySystem _assembly;
    private readonly DroneValidationStateService _validation;
    private readonly INotificationService _notifications;
    private readonly FlightTutorialService _tutorial;
    private bool _paused, _returning, _crashed;
    private bool _missionFinishing;
    private float _previousTimeScale;
    private bool _previousAudioPause;

    public FlightMenuService(IEventBus bus,
        [InjectOptional] FlightEnvironmentCatalog catalog = null,
        [InjectOptional] Clean_AssemblySystem assembly = null,
        [InjectOptional] DroneValidationStateService validation = null,
        [InjectOptional] INotificationService notifications = null,
        [InjectOptional] FlightTutorialService tutorial = null)
    {
        _bus = bus;
        _catalog = catalog;
        _assembly = assembly;
        _validation = validation;
        _notifications = notifications;
        _tutorial = tutorial;
    }

    public void Initialize()
    {
        _pauseSubscription = _bus.Subscribe<ToggleFlightPauseRequest>(_ => TogglePause());
        _returnSubscription = _bus.Subscribe<ReturnToAssemblyRequest>(_ => Return());
        _restartSubscription = _bus.Subscribe<RestartFlightRequest>(e => Restart(e.ScenePath));
        _crashSubscription = _bus.Subscribe<FlightEndedEvent>(_ => _crashed = true);
        _missionSubscription = _bus.Subscribe<StartFlightMissionRequest>(e => StartMission(e.MissionId));
        MissionEvents.MissionCompleted += OnMissionCompleted;
        _tutorialTransition = _bus.Subscribe<TutorialSceneTransitionRequest>(_ => Resume());
    }

    private void OnMissionCompleted(string missionName)
    {
        var mission = FlightSession.Mission;
        if (mission != null && mission.FlightTimeLimit > 0f && mission.MissionName == missionName)
            _missionFinishing = true;
    }

    private void StartMission(string missionId)
    {
        if (_returning || _crashed || _missionFinishing) return;
        var entry = _catalog?.FindMission(missionId);
        if (_catalog == null || !_catalog.IsAvailableFlightMission(entry))
        {
            _notifications?.Warning("Полётная миссия недоступна.");
            return;
        }
        var environment = _catalog.Find(entry.environmentId);
        if (!Application.CanStreamedLevelBeLoaded(environment.scenePath) ||
            !Application.CanStreamedLevelBeLoaded(_catalog.coreScenePath))
        {
            _notifications?.Warning("Локация миссии отсутствует в сборке.");
            return;
        }
        string droneId = null;
        if (_assembly != null && FlightSession.Drone?.Parts != null)
            foreach (var part in FlightSession.Drone.Parts)
                if (part != null && _assembly.TryGetDroneForPart(part.InstanceId, out var drone))
                { droneId = drone.InstanceId; break; }
        if (droneId == null || _validation == null)
        {
            _notifications?.Warning("Не удалось проверить текущий дрон для миссии.");
            return;
        }
        if (entry.freeFlight ? !_validation.ValidateForFlight(droneId) :
            !_validation.MeetsMissionRequirements(droneId, entry.mission.Requirements)) return;
        _tutorial?.CancelAutoStart();

        var previousMission = FlightSession.Mission;
        var previousEnvironment = FlightSession.EnvironmentId;
        bool previousSkipTutorial = FlightSession.SkipTutorialAutoStart;
        bool previousFreeFlight = FlightSession.FreeFlightSelected;
        FlightSession.Mission = entry.freeFlight ? null : entry.mission;
        FlightSession.FreeFlightSelected = entry.freeFlight;
        FlightSession.EnvironmentId = environment.id;
        FlightSession.SkipTutorialAutoStart = true;
        if (Restart(_catalog.coreScenePath)) return;
        FlightSession.Mission = previousMission;
        FlightSession.EnvironmentId = previousEnvironment;
        FlightSession.SkipTutorialAutoStart = previousSkipTutorial;
        FlightSession.FreeFlightSelected = previousFreeFlight;
    }

    private void TogglePause()
    {
        if (_returning || _crashed) return;
        if (_paused) Resume();
        else
        {
            _previousTimeScale = Time.timeScale;
            _previousAudioPause = AudioListener.pause;
            _paused = true;
            Time.timeScale = 0;
            AudioListener.pause = true;
        }
        _bus.Publish(new PauseStateChangedEvent
        {
            IsPaused = _paused, PausedState = AppState.Flight,
            Reason = PauseInitiator.User, Timestamp = DateTime.UtcNow
        });
    }

    private void Resume()
    {
        if (!_paused) return;
        Time.timeScale = _previousTimeScale;
        AudioListener.pause = _previousAudioPause;
        _paused = false;
    }

    private async void Return()
    {
        if (_returning) return;
        _returning = true;
        Resume();
        try { await new LoadingSceneTransition().LoadAsync(MenuNavigationService.ConstructorScenePath); }
        catch (Exception exception)
        {
            _returning = false;
            Debug.LogException(exception);
        }
    }

    private bool Restart(string scenePath)
    {
        if (_returning) return false;
        _returning = true;
        Resume();
        try
        {
            if (SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single) == null)
                throw new InvalidOperationException($"Could not restart flight scene {scenePath}.");
            return true;
        }
        catch (Exception exception)
        {
            _returning = false;
            Debug.LogException(exception);
            return false;
        }
    }

    public void Dispose()
    {
        _pauseSubscription?.Dispose();
        _returnSubscription?.Dispose();
        _restartSubscription?.Dispose();
        _crashSubscription?.Dispose();
        _missionSubscription?.Dispose();
        _tutorialTransition?.Dispose();
        MissionEvents.MissionCompleted -= OnMissionCompleted;
        Resume();
    }
}
