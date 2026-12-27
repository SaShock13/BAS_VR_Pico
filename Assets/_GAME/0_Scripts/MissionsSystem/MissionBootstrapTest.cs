using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Zenject;

public class MissionBootstrapTest : MonoBehaviour
{
    [SerializeField] private MissionController controller;

    [SerializeField] private MissionDefinition mission;

    [SerializeField] private SceneMissionBinder binder;

    [SerializeField] private InputActionReference startMissionAction;
    [SerializeField] private bool startTutorialOnLoad;
    [SerializeField] private AssemblyEnvironmentBootstrap assemblyEnvironment;

    private InputAction _startAction;
    private bool _enabledAction;
    private Coroutine _startup;
    [Inject(Optional = true)] private TutorialNavigationService _tutorialNavigation;

    private void Start()
    {
        if (gameObject.scene.path != MenuNavigationService.ConstructorScenePath) return;
        _tutorialNavigation?.ConfigureAssembly(controller, binder, CancelStartup);
        if (startTutorialOnLoad || TutorialSession.Pending.HasValue)
            _startup = StartCoroutine(StartTutorialAfterDelay());
    }

    private IEnumerator StartTutorialAfterDelay()
    {
        while (assemblyEnvironment != null && !assemblyEnvironment.IsReady)
            yield return null;
        yield return new WaitForSecondsRealtime(5f);
        _startup = null;
        if (TutorialSession.Pending.HasValue)
        {
            _tutorialNavigation?.StartPendingAssembly();
            yield break;
        }
        if (TutorialStartupSettings.Enabled && controller != null && controller.State == MissionState.Inactive)
            StartTestMission();
    }

    private void OnEnable()
    {
        _startAction = startMissionAction != null ? startMissionAction.action : null;
        if (_startAction == null)
            return;
        _startAction.performed += OnStartMission;
        _enabledAction = !_startAction.enabled;
        if (_enabledAction)
            _startAction.Enable();
    }

    private void OnDisable()
    {
        CancelStartup();
        if (_startAction == null)
            return;
        _startAction.performed -= OnStartMission;
        if (_enabledAction)
            _startAction.Disable();
        _startAction = null;
    }

    private void OnStartMission(InputAction.CallbackContext context) => StartTestMission();

    public void StartTestMission()
    {
        if (FlightSession.Mission != null)
            return;
        if (controller == null || mission == null || binder == null)
        {
            Debug.LogError("Mission bootstrap references are not assigned.", this);
            return;
        }
        if (controller.State == MissionState.Running || controller.State == MissionState.Paused)
            return;

        CancelStartup();
        var runtime =
            MissionFactory.CreateRuntime(
                mission,
                binder);

        controller.StartMission(runtime);
    }

    private void CancelStartup()
    {
        if (_startup == null)
            return;
        StopCoroutine(_startup);
        _startup = null;
    }
}
