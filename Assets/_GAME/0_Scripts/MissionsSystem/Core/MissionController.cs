using UnityEngine;

public class MissionController : MonoBehaviour  /// todo UI сделать или использовать сервис уведомлений INotificationService?
{
    [SerializeField] private Transform player;
    [SerializeField] private MissionWorldMarker worldMarker;

    private MissionRuntime _runtime;
    private MissionContext _context;
    private MissionRuntime _armedMission;
    private Transform _startZone;
    private float _startRadiusSquared;
    public event System.Action<bool, float> TimedFlightEnded;
    public MissionWorldMarker WorldMarker => worldMarker;
    public Transform PlayerTransform => player;
    public Transform FlightTarget => _armedMission != null ? _startZone :
        State == MissionState.Running ? _runtime.CurrentStep?.Target : null;
    public int RemainingFlightSeconds => State == MissionState.Running && _runtime.FlightTimeLimit > 0f
        ? Mathf.CeilToInt(Mathf.Max(0f, _runtime.FlightTimeLimit - _context.ElapsedMissionTime)) : -1;

    public void ArmFlightMission(MissionRuntime runtime, Transform drone, Transform startZone, float radius)
    {
        StopMission();
        player = drone;
        _armedMission = runtime;
        _startZone = startZone;
        _startRadiusSquared = radius * radius;
        if (worldMarker != null)
            worldMarker.Initialize(drone);
        MissionEvents.TargetChanged?.Invoke(startZone);
    }

    public MissionState State =>
        _runtime?.State ?? MissionState.Inactive;

    public void SkipTutorialStep(MissionDefinition definition, int expectedStep) =>
        _runtime?.SkipTutorialStep(definition, expectedStep);

    private void Update()
    {
        if (_armedMission != null && player != null && _startZone != null &&
            (player.position - _startZone.position).sqrMagnitude <= _startRadiusSquared)
            StartMission(_armedMission);

        if (_runtime == null || _runtime.State != MissionState.Running || Time.timeScale <= 0f)
            return;

        _context.ElapsedMissionTime += Time.deltaTime;
        var runtime = _runtime;
        var elapsed = _context.ElapsedMissionTime;
        bool timed = runtime.FlightTimeLimit > 0f;
        if (timed && elapsed >= runtime.FlightTimeLimit)
        {
            runtime.FailFlight("Время вышло");
            TimedFlightEnded?.Invoke(false, elapsed);
            return;
        }
        runtime.Tick();
        if (timed && runtime.State == MissionState.Completed)
            TimedFlightEnded?.Invoke(true, elapsed);
    }

    public void StartMission(MissionRuntime runtime)
    {
        StopMission();
        if (worldMarker != null)
            worldMarker.Initialize(player);

        _runtime = runtime;

        _context = new MissionContext
        {
            Player = player,
            Controller = this,
            ElapsedMissionTime = 0
        };

        runtime.Start(_context);
    }

    public void StopMission()
    {
        if (_runtime != null || _armedMission != null)
            MissionEvents.TargetChanged?.Invoke(null);
        _armedMission = null;
        _startZone = null;
        _runtime?.Stop();
        _runtime = null;
    }

    public void FailFlightMission(string reason)
    {
        _runtime ??= _armedMission;
        _armedMission = null;
        _startZone = null;
        _runtime?.FailFlight(reason);
    }

    private void OnDisable() => StopMission();
}
