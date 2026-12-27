using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;
using Zenject;

public sealed class ComfortLocomotionView : MonoBehaviour
{
    [SerializeField] private ControllerInputActionManager leftController, rightController;
    [SerializeField] private ContinuousMoveProvider move;
    [SerializeField] private ContinuousTurnProvider smoothTurn;
    [SerializeField] private SnapTurnProvider snapTurn;
    private IComfortSettings settings;

    [Inject]
    public void Construct(IComfortSettings value) { settings = value; settings.Changed += Refresh; }
    private void Start() => Refresh();
    private void Refresh()
    {
        if (settings == null) return;
        // Left stick walks/aims teleport; right stick always controls turning.
        leftController.smoothMotionEnabled = !settings.Teleport;
        rightController.smoothMotionEnabled = false;
        leftController.smoothTurnEnabled = rightController.smoothTurnEnabled = settings.SmoothTurn;
        move.moveSpeed = settings.WalkSpeed;
        move.enabled = !settings.Teleport;
        smoothTurn.turnSpeed = settings.TurnSpeed;
        snapTurn.turnAmount = settings.SnapAngle;
        snapTurn.enableTurnAround = false;
        smoothTurn.enabled = settings.SmoothTurn;
        snapTurn.enabled = !settings.SmoothTurn;
    }
    private void OnDestroy() { if (settings != null) settings.Changed -= Refresh; }
}
