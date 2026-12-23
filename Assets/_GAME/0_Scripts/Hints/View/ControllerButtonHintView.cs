using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Zenject;

// Stays on the SDK model loader; its surface visual is a sibling so reconnects
// can replace the model without destroying the hint component or its assets.
public sealed class ControllerButtonHintView : MonoBehaviour
{
    [SerializeField] private ControllerButtonHintId button = ControllerButtonHintId.PartsMenu;
    [SerializeField] private ControllerButtonPressVisual visual;
    [SerializeField] private InputActionReference isTrackedAction;
    [SerializeField] private InputActionReference buttonAction;
    [SerializeField, Tooltip("Enable only for dedicated hint-observation actions, never shared gameplay actions.")]
    private bool manageButtonAction;
    [SerializeField] private string buttonBoneName = "SkinLMenu";
    [SerializeField, Min(0f)] private float hintDelay = 2f;
    private IControllerButtonHintService _service;
    private InputAction _tracking;
    private InputAction _buttonAction;
    private Coroutine _pulse;
    private Coroutine _rebind;
    private bool _showing;
    private bool _subscribed;
    private bool _focused = true;
    private bool _paused;
    private bool _enabledButtonAction;
    private ControllerButtonHintProfiles _profiles;

    [Inject]
    public void Construct(IControllerButtonHintService service)
    {
        Unsubscribe();
        _service = service;
        if (isActiveAndEnabled)
            Subscribe();
    }

    private void Awake() { if (visual != null) visual.Unbind(); }
    private void OnEnable() => Subscribe();

    private void Subscribe()
    {
        if (_subscribed || _service == null)
            return;
        _service.Changed += OnHintChanged;
        SparrowControllerModels.ModelChanged += OnModelChanged;
        if (_profiles == null) _profiles = Resources.Load<ControllerButtonHintProfiles>("ControllerButtonHintProfiles");
        _tracking = isTrackedAction != null ? isTrackedAction.action : null;
        _buttonAction = buttonAction != null ? buttonAction.action : null;
        if (_tracking != null)
        {
            _tracking.performed += OnTrackingChanged;
            _tracking.canceled += OnTrackingChanged;
        }
        if (_buttonAction != null)
        {
            _buttonAction.performed += OnButtonChanged;
            _buttonAction.canceled += OnButtonChanged;
        }
        _subscribed = true;
        Refresh();
    }

    private void Unsubscribe()
    {
        if (_subscribed)
        {
            _service.Changed -= OnHintChanged;
            SparrowControllerModels.ModelChanged -= OnModelChanged;
            if (_tracking != null)
            {
                _tracking.performed -= OnTrackingChanged;
                _tracking.canceled -= OnTrackingChanged;
            }
            if (_buttonAction != null)
            {
                _buttonAction.performed -= OnButtonChanged;
                _buttonAction.canceled -= OnButtonChanged;
            }
        }
        _subscribed = false;
        ReleaseButtonAction();
        _tracking = _buttonAction = null;
        StopPulse();
    }

    private void OnHintChanged(ControllerButtonHintId _) => Refresh();
    private void OnModelChanged(Transform loader)
    {
        if (loader == transform && _showing) BindVisual();
    }
    private void OnTrackingChanged(InputAction.CallbackContext _) => Refresh();
    private void OnButtonChanged(InputAction.CallbackContext _) => UpdatePhysicalPress();
    private void UpdatePhysicalPress()
    {
        if (visual != null)
            visual.SetPhysicalPressed(_buttonAction != null && _buttonAction.enabled
                && _buttonAction.ReadValue<float>() > 0.05f);
    }

    private void OnTransformChildrenChanged()
    {
        if (_showing && isActiveAndEnabled && _rebind == null)
            _rebind = StartCoroutine(RebindAfterModelChange());
    }

    private IEnumerator RebindAfterModelChange()
    {
        yield return null;
        _rebind = null;
        if (_showing)
            BindVisual();
    }

    private void OnApplicationFocus(bool focused) { _focused = focused; Refresh(); }
    private void OnApplicationPause(bool paused) { _paused = paused; Refresh(); }
    private void OnDisable() => Unsubscribe();

    private void Refresh()
    {
        bool tracked = _tracking == null || (_tracking.enabled && _tracking.IsPressed());
        if (!_subscribed || visual == null || !_focused || _paused || !tracked
            || !_service.IsHighlighted(button) || button == ControllerButtonHintId.None)
        {
            StopPulse();
            ReleaseButtonAction();
            return;
        }
        AcquireButtonAction();
        if (_pulse == null && !_showing)
            _pulse = StartCoroutine(Pulse());
    }

    private void AcquireButtonAction()
    {
        if (manageButtonAction && _buttonAction != null && !_buttonAction.enabled)
        {
            _enabledButtonAction = true;
            _buttonAction.Enable();
        }
    }

    private void ReleaseButtonAction()
    {
        if (_enabledButtonAction && _buttonAction != null)
            _buttonAction.Disable();
        _enabledButtonAction = false;
    }

    private IEnumerator Pulse()
    {
        // Always yield once so even a zero delay cannot leave a completed
        // coroutine handle assigned after StartCoroutine returns.
        if (hintDelay > 0f)
            yield return new WaitForSecondsRealtime(hintDelay);
        else
            yield return null;
        _pulse = null;
        _showing = true;
        BindVisual();
    }

    private void BindVisual()
    {
        if (visual == null)
            return;
        // The visible skin may be a nested cosmetic model; hidden SDK bones
        // must never receive the surface of another controller geometry.
        var skins = GetComponentsInChildren<SkinnedMeshRenderer>(false);
        foreach (var skin in skins)
        {
            if (!skin.enabled) continue;
            string boneName = buttonBoneName;
            var bone = System.Array.Find(skin.bones, b => b != null && b.name == boneName);
            if (bone == null)
            {
                boneName = buttonBoneName.Replace("SkinR", "SkinL");
                bone = System.Array.Find(skin.bones, b => b != null && b.name == boneName);
            }
            if (bone != null && _profiles != null && _profiles.TryGet(skin.sharedMesh, boneName, out var mesh))
            {
                visual.Bind(bone, mesh);
                UpdatePhysicalPress();
                return;
            }
        }
        visual.Unbind();
    }

    private void StopPulse()
    {
        if (_pulse != null)
            StopCoroutine(_pulse);
        if (_rebind != null)
            StopCoroutine(_rebind);
        _pulse = _rebind = null;
        _showing = false;
        if (visual != null)
            visual.Unbind();
    }
}
