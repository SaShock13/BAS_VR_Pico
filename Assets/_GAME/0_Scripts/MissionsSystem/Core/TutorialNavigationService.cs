using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

public sealed class StartTutorialRequest : IAppEvent
{
    public string EventId => nameof(StartTutorialRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public TutorialKind Kind;
}

public sealed class StopTutorialRequest : IAppEvent
{
    public string EventId => nameof(StopTutorialRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public TutorialKind Kind;
}

public static class TutorialSession
{
    public static TutorialKind? Pending;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => Pending = null;
}

public sealed class SkipTutorialStepRequest : IAppEvent
{
    public string EventId => nameof(SkipTutorialStepRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public TutorialKind Kind;
    public int StepIndex;
}

public sealed class TutorialNavigationService : IInitializable, IDisposable
{
    private readonly IEventBus _bus;
    private readonly TutorialCatalog _catalog;
    private readonly INotificationService _notifications;
    private readonly Clean_AssemblySystem _assembly;
    private readonly FlightTutorialService _flight;
    private readonly Scene _scene;
    private IDisposable _subscription, _stopSubscription, _skipSubscription;
    private MissionController _controller;
    private SceneMissionBinder _binder;
    private Action _cancelAssemblyAutoStart;
    private bool _busy;
    private bool _disposed;

    public TutorialNavigationService(IEventBus bus, TutorialCatalog catalog, INotificationService notifications,
        Scene scene, [InjectOptional] Clean_AssemblySystem assembly = null,
        [InjectOptional] FlightTutorialService flight = null)
    { _bus = bus; _catalog = catalog; _notifications = notifications; _scene = scene; _assembly = assembly; _flight = flight; }

    public void Initialize()
    {
        _subscription = _bus.Subscribe<StartTutorialRequest>(e => Start(e.Kind));
        _skipSubscription = _bus.Subscribe<SkipTutorialStepRequest>(e =>
        {
            var definition = _catalog.Get(e.Kind);
            if (e.Kind == TutorialKind.Flight) _flight?.SkipTutorialStep(definition, e.StepIndex);
            else _controller?.SkipTutorialStep(definition, e.StepIndex);
        });
        _stopSubscription = _bus.Subscribe<StopTutorialRequest>(e =>
        {
            if (e.Kind == TutorialKind.Flight) _flight?.StopTutorial();
            else
            {
                _cancelAssemblyAutoStart?.Invoke();
                _controller?.StopMission();
            }
        });
    }
    public void ConfigureAssembly(MissionController controller, SceneMissionBinder binder, Action cancelAutoStart = null)
    { _controller = controller; _binder = binder; _cancelAssemblyAutoStart = cancelAutoStart; }

    public void StartPendingAssembly()
    {
        if (TutorialSession.Pending is not TutorialKind kind || kind == TutorialKind.Flight) return;
        TutorialSession.Pending = null;
        Start(kind);
    }

    private async void Start(TutorialKind kind)
    {
        if (_busy || _disposed || _catalog.Get(kind) == null) return;
        _busy = true;
        var previousPending = TutorialSession.Pending;
        var previousMission = FlightSession.Mission;
        var previousDrone = FlightSession.Drone;
        var previousDroneName = FlightSession.DroneName;
        var previousEnvironment = FlightSession.EnvironmentId;
        var previousMode = FlightSession.Mode;
        var previousPhysics = FlightSession.Physics;
        bool previousBatterySpeed = FlightSession.AcceleratedBatteryDischarge;
        var previousSkip = FlightSession.SkipTutorialAutoStart;
        bool previousFreeFlight = FlightSession.FreeFlightSelected;
        var previousProject = AssemblyProjectSession.ActiveId;
        var previousProjectName = AssemblyProjectSession.ActiveName;
        bool changingScene = false;
        try
        {
            if (kind == TutorialKind.Flight && _flight != null && _flight.CanStart)
            {
                _bus.Publish(new StartFlightTutorialRequest());
                return;
            }
            bool inAssembly = _scene.path == MenuNavigationService.ConstructorScenePath;
            if (kind != TutorialKind.Flight && inAssembly && _controller != null && _binder != null)
            {
                _cancelAssemblyAutoStart?.Invoke();
                _controller.StopMission();
                if (kind == TutorialKind.Customization && !_assembly.HasPartOfType(PartType.BottomPlate))
                {
                    var demo = _catalog.CreateDemoDrone();
                    var origin = _controller.PlayerTransform != null ? _controller.PlayerTransform : _controller.transform;
                    var forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up).normalized;
                    await _assembly.SpawnAssembly(demo, origin.position + forward + Vector3.up * .8f, true);
                    if (_disposed || !_scene.isLoaded) return;
                }
                _controller.StartMission(MissionFactory.CreateRuntime(_catalog.Get(kind), _binder));
                return;
            }
            string path = kind == TutorialKind.Flight ? _catalog.FlightEnvironments.coreScenePath : MenuNavigationService.ConstructorScenePath;
            if (!Application.CanStreamedLevelBeLoaded(path))
                throw new InvalidOperationException("Учебная сцена отсутствует в сборке.");
            if (inAssembly) _assembly.Save();
            // Save may create a project; retain it if the transition fails.
            previousProject = AssemblyProjectSession.ActiveId;
            previousProjectName = AssemblyProjectSession.ActiveName;
            changingScene = true;
            TutorialSession.Pending = kind;
            FlightSession.Mission = null;
            FlightSession.FreeFlightSelected = false;
            if (kind == TutorialKind.Flight)
            {
                if (_catalog.DemoDrone?.Parts == null || _catalog.DemoDrone.Parts.Count == 0)
                    throw new InvalidOperationException("Учебный дрон не настроен.");
                FlightSession.Drone = _catalog.CreateDemoDrone();
                FlightSession.DroneName = "Учебный дрон";
                FlightSession.Mode = FlightMode.Arcade;
                FlightSession.Physics = null;
                FlightSession.AcceleratedBatteryDischarge = false;
                FlightSession.EnvironmentId = _catalog.FlightEnvironments.Environments[0].id;
                FlightSession.SkipTutorialAutoStart = false;
            }
            else
            {
                AssemblyProjectSession.ActiveId = null;
                AssemblyProjectSession.ActiveName = "Учебная сборка";
            }
            _bus.Publish(new TutorialSceneTransitionRequest());
            await new LoadingSceneTransition().LoadAsync(path);
        }
        catch (Exception exception)
        {
            if (changingScene)
            {
                TutorialSession.Pending = previousPending;
                FlightSession.Mission = previousMission;
                FlightSession.Drone = previousDrone;
                FlightSession.DroneName = previousDroneName;
                FlightSession.EnvironmentId = previousEnvironment;
                FlightSession.Mode = previousMode;
                FlightSession.Physics = previousPhysics;
                FlightSession.AcceleratedBatteryDischarge = previousBatterySpeed;
                FlightSession.SkipTutorialAutoStart = previousSkip;
                FlightSession.FreeFlightSelected = previousFreeFlight;
                AssemblyProjectSession.ActiveId = previousProject;
                AssemblyProjectSession.ActiveName = previousProjectName;
            }
            Debug.LogException(exception);
            if (!_disposed) _notifications.Warning("Не удалось запустить обучение: " + exception.Message);
        }
        finally { _busy = false; }
    }

    public void Dispose() { _disposed = true; _subscription?.Dispose(); _stopSubscription?.Dispose(); _skipSubscription?.Dispose(); }
}

public sealed class TutorialSceneTransitionRequest : IAppEvent
{
    public string EventId => nameof(TutorialSceneTransitionRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
