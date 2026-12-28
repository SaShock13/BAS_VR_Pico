using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public sealed class BodyCustomizationView : MonoBehaviour
{
    [SerializeField] private PartPanelUI partPanel;
    [SerializeField] private GameObject controls;
    [SerializeField] private GameObject content;
    [SerializeField] private GameObject[] standardSections;
    [SerializeField] private TMP_Text title, values, handleLabel;
    [SerializeField] private Button[] modeButtons, regionButtons;
    [SerializeField] private Transform gizmo;
    [SerializeField] private BodyEditHandle[] handles;
    [SerializeField] private Mesh[] handleMeshes;
    [SerializeField] private MeshFilter[] handleFilters;
    private InspectorService _inspector;
    private BodyCustomizationService _service;
    private IEventBus _bus;
    private BodyCustomizationService.Session _session;
    private BodyEditHandle _dragging;
    private BodyEditMode _mode;
    private BodyEditRegion _region;
    private bool _showGizmo, _showContent;
    private float _nextText;
    private IDisposable _changed, _grabbed;
    private MenuButtonHintService _menuHints;
    private MenuButtonHintView[] _hintViews;

    [Inject]
    public void Construct(InspectorService inspector, BodyCustomizationService service, IEventBus bus,
        MenuButtonHintService menuHints = null)
    {
        _inspector = inspector; _service = service; _bus = bus;
        _menuHints = menuHints;
        _hintViews = controls.GetComponentsInChildren<MenuButtonHintView>(true);
        if (_menuHints != null) _menuHints.Changed += RefreshHints;
        foreach (var handle in handles) handle.Configure(this);
        inspector.Updated += OnInspected; inspector.Cleared += Clear;
        _changed = bus.Subscribe<BodyCustomizationChangedEvent>(OnChanged);
        _grabbed = bus.Subscribe<PartGrabStartedEvent>(_ => HideGizmo());
        Clear(); inspector.RefreshSelectedPart();
    }

    private void OnDestroy()
    {
        if (_menuHints != null) _menuHints.Changed -= RefreshHints;
        if (_inspector != null) { _inspector.Updated -= OnInspected; _inspector.Cleared -= Clear; }
        _changed?.Dispose(); _grabbed?.Dispose();
        if (partPanel != null) partPanel.SetCustomEditorActive(this, false, standardSections);
    }
    private void OnDisable() => HideGizmo();

    private void OnInspected(InspectionContext context)
    {
        string id = context.Part.InstanceId;
        if (_session == null || _session.Part.InstanceId != id)
        {
            HideGizmo(); _showContent = false; _mode = BodyEditMode.Scale; _region = BodyEditRegion.Whole;
        }
        if (!_service.TryOpen(id, out _session)) { Clear(); return; }
        controls.SetActive(true); SetSections(); RefreshMode(); Refresh();
    }

    private void Clear()
    {
        HideGizmo(); _session = null;
        if (controls != null) controls.SetActive(false);
        if (partPanel != null) partPanel.SetCustomEditorActive(this, false, standardSections);
    }

    private void OnChanged(BodyCustomizationChangedEvent e)
    {
        if (_session == null || e.InstanceId != _session.Part.InstanceId) return;
        _service.TryOpen(e.InstanceId, out _session);
        Refresh();
    }

    public void ToggleProperties()
    {
        _showContent = !_showContent;
        if (!_showContent) HideGizmo();
        SetSections();
        if (!_showContent && _session != null)
            _bus.Publish(new PartMaterialPanelOpenedEvent { InstanceId = _session.Part.InstanceId, Timestamp = DateTime.UtcNow });
    }
    private void SetSections()
    {
        if (content != null) content.SetActive(_showContent);
        if (partPanel != null) partPanel.SetCustomEditorActive(this, _session != null && _showContent, standardSections);
        RefreshHints();
    }

    public void Whole() => SetRegion(BodyEditRegion.Whole);
    public void Nose() => SetRegion(BodyEditRegion.Nose);
    public void Middle() => SetRegion(BodyEditRegion.Middle);
    public void Tail() => SetRegion(BodyEditRegion.Tail);
    public void ScaleMode() => SetMode(BodyEditMode.Scale);
    public void MoveMode() => SetMode(BodyEditMode.Move);
    public void RotateMode() => SetMode(BodyEditMode.Rotate);
    public void XMinus() => Step(0, -1);
    public void XPlus() => Step(0, 1);
    public void YMinus() => Step(1, -1);
    public void YPlus() => Step(1, 1);
    public void ZMinus() => Step(2, -1);
    public void ZPlus() => Step(2, 1);

    private void SetRegion(BodyEditRegion region)
    {
        FinishDrag(); _region = region;
        if (region != BodyEditRegion.Whole) _mode = BodyEditMode.Scale;
        RefreshMode(); Refresh();
    }
    private void SetMode(BodyEditMode mode)
    {
        if (_region != BodyEditRegion.Whole && mode != BodyEditMode.Scale) return;
        FinishDrag(); _mode = mode; RefreshMode(); Refresh();
    }

    private void RefreshMode()
    {
        for (int i = 0; i < modeButtons.Length; i++)
        {
            modeButtons[i].interactable = _region == BodyEditRegion.Whole || i == 0;
            modeButtons[i].image.color = i == (int)_mode ? new Color(.15f,.34f,.4f) : new Color(.08f,.16f,.2f);
        }
        for (int i = 0; i < regionButtons.Length; i++)
            regionButtons[i].image.color = i == (int)_region ? new Color(.15f,.34f,.4f) : new Color(.08f,.16f,.2f);
        string region = _region == BodyEditRegion.Whole ? "Весь корпус" : _region == BodyEditRegion.Nose ? "Нос (+Z)" : _region == BodyEditRegion.Middle ? "Середина" : "Хвост (−Z)";
        LocalizedGameText.Set(title, region + (_mode == BodyEditMode.Scale ? " • размер ±5%" : _mode == BodyEditMode.Move ? " • сдвиг ±1 мм" : " • поворот ±1°"));
        for (int i = 0; i < handleFilters.Length; i++) handleFilters[i].sharedMesh = handleMeshes[(int)_mode];
        RefreshHints();
    }

    private void RefreshHints()
    {
        if (_menuHints == null || _hintViews == null) return;
        bool material = _menuHints.IsHighlighted("Part.Material") || _menuHints.IsHighlighted("Part.Color")
            || _menuHints.IsHighlighted("Part.Smoothness") || _menuHints.IsHighlighted("Part.Metallic");
        bool shape = _menuHints.IsHighlighted("Body.ScaleMode") || _menuHints.IsHighlighted("Body.MoveMode")
            || _menuHints.IsHighlighted("Body.RotateMode");
        bool regionReady = !_menuHints.IsHighlighted("Body.Nose") || _region == BodyEditRegion.Nose;
        regionReady &= !_menuHints.IsHighlighted("Body.Whole") || _region == BodyEditRegion.Whole;
        bool modeReady = (!_menuHints.IsHighlighted("Body.ScaleMode") || _mode == BodyEditMode.Scale)
            && (!_menuHints.IsHighlighted("Body.MoveMode") || _mode == BodyEditMode.Move)
            && (!_menuHints.IsHighlighted("Body.RotateMode") || _mode == BodyEditMode.Rotate);
        foreach (var view in _hintViews)
        {
            bool available = view.TargetId switch
            {
                "Body.ToggleProperties" => material || !shape ? _showContent : !_showContent,
                "Body.Whole" => _showContent && _region != BodyEditRegion.Whole,
                "Body.Nose" => _showContent && _region != BodyEditRegion.Nose,
                "Body.ScaleMode" => _showContent && regionReady && _mode != BodyEditMode.Scale,
                "Body.MoveMode" => _showContent && regionReady && _mode != BodyEditMode.Move,
                "Body.RotateMode" => _showContent && regionReady && _mode != BodyEditMode.Rotate,
                _ => _showContent && regionReady && modeReady
            };
            view.SetAvailable(available);
        }
    }

    private void Step(int axis, float sign)
    {
        if (_session == null || _dragging != null) return;
        var state = _session.Current;
        if (_mode == BodyEditMode.Scale)
        {
            var value = state.RegionScale(_region); value[axis] += .05f * sign; state.SetRegionScale(_region, value);
        }
        else if (_mode == BodyEditMode.Move) state.Offset[axis] += .001f * sign;
        else state.EulerAngles[axis] += sign;
        Request(state);
    }

    public void ResetCurrent()
    {
        if (_session == null || _dragging != null) return;
        var state = _session.Current;
        if (_mode == BodyEditMode.Scale) state.SetRegionScale(_region, Vector3.one);
        else if (_mode == BodyEditMode.Move) state.Offset = Vector3.zero;
        else state.EulerAngles = Vector3.zero;
        Request(state);
    }

    private void Request(BodyCustomizationState state)
    {
        _bus.Publish(new SetBodyCustomizationRequest { InstanceId = _session.Part.InstanceId, State = state, Timestamp = DateTime.UtcNow });
    }

    public void ToggleGizmo()
    {
        if (_session == null || _session.View.IsGrabbed || PartSpawnAnimator.IsAnimating(_session.View.transform)) return;
        if (_showGizmo) HideGizmo(); else { _showGizmo = true; Refresh(); }
    }
    private void HideGizmo()
    {
        _showGizmo = false; FinishDrag();
        if (gizmo != null) gizmo.gameObject.SetActive(false);
        if (handleLabel != null) LocalizedGameText.Set(handleLabel, "Ручки: выкл.");
    }
    private void FinishDrag()
    {
        if (_dragging == null) return;
        _dragging = null;
        if (_session != null && _bus != null)
            _bus.Publish(new CommitBodyCustomizationRequest { InstanceId = _session.Part.InstanceId, Timestamp = DateTime.UtcNow });
    }

    private void Refresh()
    {
        if (_session == null || _session.View == null) { HideGizmo(); return; }
        if (_dragging == null || Time.unscaledTime >= _nextText)
        {
            var s = _session.Current;
            var value = _mode == BodyEditMode.Scale ? s.RegionScale(_region) * 100f : _mode == BodyEditMode.Move ? s.Offset * 1000f : s.EulerAngles;
            LocalizedGameText.SetFormat(values, _mode == BodyEditMode.Scale ? "X {0:1}% / Y {1:1}% / Z {2:1}%" :
                _mode == BodyEditMode.Move ? "X {0:1} / Y {1:1} / Z {2:1} мм" : "X {0:1}° / Y {1:1}° / Z {2:1}°", value.x, value.y, value.z);
            _nextText = Time.unscaledTime + .1f;
        }
        gizmo.gameObject.SetActive(_showGizmo);
        LocalizedGameText.Set(handleLabel, _showGizmo ? "Ручки: вкл." : "Ручки: выкл.");
        if (!_showGizmo) return;
        var t = _session.View.transform;
        var bounds = _session.Body.CurrentBounds;
        var center = _session.Body.RegionCenter(_region);
        gizmo.SetPositionAndRotation(t.position, t.rotation);
        for (int i = 0; i < handles.Length; i++)
        {
            int axis = handles[i].Axis;
            var direction = ScaleDirection(axis);
            var basis = _mode == BodyEditMode.Move ? (t.parent != null ? t.parent.rotation : Quaternion.identity) : t.rotation;
            var worldDirection = basis * direction;
            Vector3 position;
            Quaternion rotation;
            if (_mode == BodyEditMode.Rotate)
            {
                position = t.TransformPoint(center) + t.TransformDirection(Axis((axis + 1) % 3)) *
                    (Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z) * MaxScale(t.lossyScale) + .045f);
                rotation = t.rotation * Quaternion.FromToRotation(Vector3.forward, Axis(axis));
            }
            else
            {
                position = t.TransformPoint(center) + worldDirection *
                    (bounds.extents[axis] * MaxScale(t.lossyScale) + .04f);
                rotation = _mode == BodyEditMode.Move ? Quaternion.FromToRotation(Vector3.right, worldDirection) : t.rotation;
            }
            handles[i].transform.SetPositionAndRotation(position, rotation);
        }
    }

    public bool CanStart(BodyEditHandle handle) => _showGizmo && (_dragging == null || _dragging == handle) &&
        _session != null && _session.View != null && !_session.View.IsGrabbed && !PartSpawnAnimator.IsAnimating(_session.View.transform);

    public bool BeginDrag(BodyEditHandle handle, out BodyDragFrame frame)
    {
        frame = default;
        if (!CanStart(handle) || _dragging != null) return false;
        _dragging = handle;
        var t = _session.View.transform;
        var axis = Axis(handle.Axis);
        var basis = _mode == BodyEditMode.Move ? (t.parent != null ? t.parent.rotation : Quaternion.identity) : t.rotation;
        var direction = _mode == BodyEditMode.Scale ? ScaleDirection(handle.Axis) : axis;
        float units = _mode == BodyEditMode.Move
            ? (t.parent != null ? t.parent.TransformVector(axis).magnitude : 1f)
            : Mathf.Max(.015f, _session.Body.SourceBounds.extents[handle.Axis] *
                (_region == BodyEditRegion.Whole ? 1f : .65f) *
                (t.parent != null ? t.parent.TransformVector(t.localRotation * axis).magnitude : 1f));
        frame = new BodyDragFrame { Mode = _mode, Region = _region, Start = _session.Current,
            Direction = basis * direction, Pivot = t.TransformPoint(_session.Body.RegionCenter(_region)), Units = units };
        return true;
    }

    public void PreviewDrag(BodyEditHandle handle, BodyDragFrame frame, float amount)
    {
        if (_dragging != handle || _session == null) return;
        var state = frame.Start;
        int axis = handle.Axis;
        if (frame.Mode == BodyEditMode.Scale)
        {
            var value = state.RegionScale(frame.Region); value[axis] += amount; state.SetRegionScale(frame.Region, value);
        }
        else if (frame.Mode == BodyEditMode.Move) state.Offset[axis] += amount;
        else state.EulerAngles[axis] += amount;
        if (_service.Preview(_session, state)) Refresh();
    }

    public void EndDrag(BodyEditHandle handle) { if (_dragging == handle) { FinishDrag(); Refresh(); } }
    private Vector3 ScaleDirection(int axis) => _region == BodyEditRegion.Tail && axis == 2 ? Vector3.back : Axis(axis);
    private static Vector3 Axis(int axis) => axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
    private static float MaxScale(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
}
