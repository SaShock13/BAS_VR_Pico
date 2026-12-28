using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class DroneDebugInput : MonoBehaviour
{
    public FlightInput CurrentInput { get; private set; }
    public float Vertical { get; private set; }
    public bool MotorsRunning { get; private set; }
    public event Action<bool> MotorsRunningChanged;
    private InputAction _motorToggle;
    public event Action ViewChangeRequested;
    private InputAction _left, _right;
    private InputAction _viewChange;
    private InputAction _modeSwitch;
    private InputAction _winchLeft, _winchRight;
    private bool _winchChordLatched;
    public event Action WinchActionRequested;
    public FlightControlMode ControlMode { get; private set; }
    public static event Action<FlightControlMode> ControlModeSelected;
    public static void SelectControlMode(FlightControlMode mode) => ControlModeSelected?.Invoke(mode);

    private void Awake()
    {
        ControlMode = FlightControlMode.Angle;
        _modeSwitch = InputSystem.actions?.FindAction("Flight/ModeSwitch");
        _motorToggle = InputSystem.actions?.FindAction("Flight/MotorToggle");
        if (_motorToggle == null) Debug.LogError("Missing Flight/MotorToggle in project-wide Input Actions.", this);
        if (_modeSwitch == null) Debug.LogError("Missing Flight/ModeSwitch in project-wide Input Actions.", this);
        _left = new InputAction("FlightLeft", InputActionType.Value, "<XRController>{LeftHand}/primary2DAxis");
        _right = new InputAction("FlightRight", InputActionType.Value, "<XRController>{RightHand}/primary2DAxis");
        _viewChange = new InputAction("ViewChange", InputActionType.Button);
        _viewChange.AddBinding("<XRController>{LeftHand}/primary2DAxisClick");
        _viewChange.AddBinding("<Keyboard>/pageDown");
        _winchLeft = new InputAction("WinchLeft", InputActionType.Button, "<XRController>{LeftHand}/grip");
        _winchRight = new InputAction("WinchRight", InputActionType.Button, "<XRController>{RightHand}/grip");
    }

    private void OnEnable()
    {
        ControlModeSelected += ApplyControlMode;
        if (_motorToggle != null)
        {
            _motorToggle.performed += OnMotorToggle;
            _motorToggle.Enable();
        }
        if (_modeSwitch != null)
        {
            _modeSwitch.performed += OnModeSwitch;
            _modeSwitch.Enable();
        }
        _left.Enable();
        _winchLeft.Enable();
        _winchRight.Enable();
        _winchChordLatched = false;
        _right.Enable();
        _viewChange.performed += OnViewChange;
        _viewChange.Enable();
    }

    private void OnDisable()
    {
        ControlModeSelected -= ApplyControlMode;
        if (_motorToggle != null) _motorToggle.performed -= OnMotorToggle;
        SetMotorsRunning(false);
        if (_modeSwitch != null) _modeSwitch.performed -= OnModeSwitch;
        _viewChange.performed -= OnViewChange;
        _viewChange.Disable();
        _left.Disable();
        _winchLeft.Disable();
        _winchRight.Disable();
        _right.Disable();
        CurrentInput = default;
        Vertical = 0;
    }

    private void OnDestroy()
    {
        _left.Dispose();
        _winchLeft.Dispose();
        _winchRight.Dispose();
        _right.Dispose();
        _viewChange.Dispose();
    }

    private void OnViewChange(InputAction.CallbackContext context) => ViewChangeRequested?.Invoke();
    private void OnMotorToggle(InputAction.CallbackContext context)
    {
        if (Time.timeScale > 0f) SetMotorsRunning(!MotorsRunning);
    }

    private void SetMotorsRunning(bool running)
    {
        if (MotorsRunning == running) return;
        MotorsRunning = running;
        MotorsRunningChanged?.Invoke(running);
    }
    private void OnModeSwitch(InputAction.CallbackContext context)
    {
        if (Time.timeScale == 0f) return;
        ControlMode = ControlMode == FlightControlMode.Acro ? FlightControlMode.Angle : ControlMode + 1;
    }
    private void ApplyControlMode(FlightControlMode mode) => ControlMode = mode;
    private void Update()
    {
        bool both = _winchLeft.IsPressed() && _winchRight.IsPressed();
        if (both && !_winchChordLatched && Time.timeScale > 0f) WinchActionRequested?.Invoke();
        if (both) _winchChordLatched = true;
        else if (!_winchLeft.IsPressed() && !_winchRight.IsPressed()) _winchChordLatched = false;
        var left = _left.ReadValue<Vector2>();
        var right = _right.ReadValue<Vector2>();
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            left.x += (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
            left.y += (keyboard.spaceKey.isPressed ? 1 : 0) - (keyboard.leftCtrlKey.isPressed ? 1 : 0);
            right.x += (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);
            right.y += (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
        }
        Vertical = Mathf.Clamp(left.y, -1, 1);
        CurrentInput = new FlightInput { Throttle = Mathf.Clamp01(Vertical) * 0.8f,
            Pitch = Mathf.Clamp(right.y, -1, 1), Roll = Mathf.Clamp(right.x, -1, 1), Yaw = -Mathf.Clamp(left.x, -1, 1) };
    }
}
