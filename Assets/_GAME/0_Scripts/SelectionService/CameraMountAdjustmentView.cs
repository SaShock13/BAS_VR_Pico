using System;
using TMPro;
using UnityEngine;
using Zenject;

public sealed class CameraMountAdjustmentView : MonoBehaviour
{
    [SerializeField] private GameObject controls;
    [SerializeField] private GameObject fittingContent;
    [SerializeField] private GameObject[] standardSections = Array.Empty<GameObject>();
    [SerializeField] private TMP_Text values;
    [SerializeField] private TMP_Text gizmoLabel;
    [SerializeField] private Transform gizmo;
    [SerializeField] private CameraMountRotationHandle[] handles = Array.Empty<CameraMountRotationHandle>();
    [SerializeField, Min(.1f)] private float angleStep = 5f;

    private InspectorService _inspector;
    private PartPanelUI _panel;
    private CameraMountAdjustmentService _adjustments;
    private CameraMountAdjustmentService.Session _session;
    private IEventBus _bus;
    private IDisposable _anglesSubscription, _geometrySubscription, _grabSubscription, _rebuildSubscription;
    private CameraMountRotationHandle _dragging;
    private Vector2 _dragStart;
    private string _id;
    private bool _showGizmo, _showFitting = true;
    private float _nextLabelTime;
    private bool _ownsGizmo;

    [Inject]
    public void Construct(InspectorService inspector, CameraMountAdjustmentService adjustments, IEventBus bus)
    {
        _inspector = inspector; _adjustments = adjustments; _bus = bus;
        _panel = GetComponent<PartPanelUI>();
        // Keep physical handle size independent of the world-space canvas scale.
        gizmo.SetParent(null, false); gizmo.localScale = Vector3.one; _ownsGizmo = true;
        foreach (var handle in handles) handle.Configure(this);
        inspector.Updated += OnInspected; inspector.Cleared += Clear;
        _anglesSubscription = bus.Subscribe<CameraMountAnglesChangedEvent>(e => { if (e.InstanceId == _id) Refresh(); });
        _geometrySubscription = bus.Subscribe<AssemblyGeometryChangedEvent>(_ => Rebind());
        _rebuildSubscription = bus.Subscribe<DronesRebuiltEvent>(_ => { HideGizmo(); Rebind(); });
        _grabSubscription = bus.Subscribe<PartGrabStartedEvent>(_ => HideGizmo());
        Clear(); inspector.RefreshSelectedPart();
    }

    private void OnDestroy()
    {
        HideGizmo();
        if (_panel != null) _panel.SetCustomEditorActive(this, false, standardSections);
        if (_inspector != null) { _inspector.Updated -= OnInspected; _inspector.Cleared -= Clear; }
        _anglesSubscription?.Dispose(); _geometrySubscription?.Dispose();
        _grabSubscription?.Dispose(); _rebuildSubscription?.Dispose();
        if (_ownsGizmo && gizmo != null)
        {
            if (Application.isPlaying) Destroy(gizmo.gameObject); else DestroyImmediate(gizmo.gameObject);
        }
    }
    private void OnDisable() => HideGizmo();

    private void OnInspected(InspectionContext context)
    {
        string id = context.Part.InstanceId;
        if (_id != id) { HideGizmo(); _showFitting = true; }
        if (!_adjustments.TryOpen(id, out _session)) { Clear(); return; }
        _id = id; controls.SetActive(true); SetSections(); Refresh();
    }

    private void Rebind()
    {
        if (string.IsNullOrEmpty(_id)) return;
        if (_dragging != null) HideGizmo();
        if (!_adjustments.TryOpen(_id, out _session)) { Clear(); return; }
        Refresh();
    }

    private void Clear()
    {
        HideGizmo(); _session = null; _id = null;
        if (controls != null) controls.SetActive(false);
        if (_panel != null) _panel.SetCustomEditorActive(this, false, standardSections);
    }

    public void ToggleProperties()
    {
        _showFitting = !_showFitting;
        if (!_showFitting) HideGizmo();
        SetSections();
    }
    private void SetSections()
    {
        if (fittingContent != null) fittingContent.SetActive(_showFitting);
        if (_panel != null) _panel.SetCustomEditorActive(this, _showFitting && _session != null, standardSections);
    }
    public void YawPlus() => Step(0, angleStep);
    public void YawMinus() => Step(0, -angleStep);
    public void TiltPlus() => Step(1, angleStep);
    public void TiltMinus() => Step(1, -angleStep);
    private void Step(int axis, float delta)
    {
        if (_session == null || _dragging != null) return;
        var angles = _session.Part.CameraMountAngles; angles[axis] += delta; Request(angles);
    }
    public void ResetAngles() { if (_dragging == null) Request(Vector2.zero); }
    private void Request(Vector2 angles)
    {
        if (_session != null && _bus != null)
            _bus.Publish(new SetCameraMountAnglesRequest { InstanceId = _id, Angles = angles, Timestamp = DateTime.UtcNow });
    }

    public void ToggleGizmo()
    {
        if (_session == null || _session.View.IsGrabbed || PartSpawnAnimator.IsAnimating(_session.View.transform)) return;
        if (_showGizmo) HideGizmo();
        else { _showGizmo = true; Refresh(); }
    }
    private void HideGizmo()
    {
        var dragging = _dragging; _dragging = null; _showGizmo = false;
        if (dragging != null) Commit();
        if (gizmo != null) gizmo.gameObject.SetActive(false);
        if (gizmoLabel != null) LocalizedGameText.Set(gizmoLabel, "Ручки: выкл.");
    }
    private void Refresh()
    {
        if (_session == null || !_adjustments.IsLive(_session)) { HideGizmo(); return; }
        if (_dragging == null || Time.unscaledTime >= _nextLabelTime)
        {
            LocalizedGameText.SetFormat(values, "Поворот {0:0}°   •   Наклон {1:0}°", _session.Part.CameraMountAngles.x, _session.Part.CameraMountAngles.y);
            _nextLabelTime = Time.unscaledTime + .1f;
        }
        gizmo.gameObject.SetActive(_showGizmo);
        LocalizedGameText.Set(gizmoLabel, _showGizmo ? "Ручки: вкл." : "Ручки: выкл.");
        if (!_showGizmo) return;
        gizmo.SetPositionAndRotation(_session.Geometry.UpperPivot.position, _session.View.transform.rotation);
        foreach (var handle in handles)
            handle.transform.localRotation = handle.Axis == 0 ? Quaternion.identity :
                Quaternion.AngleAxis(_session.Part.CameraMountAngles.x, Vector3.up);
    }

    public bool CanBeginDrag() => _showGizmo && _dragging == null && _session != null &&
        _adjustments.IsLive(_session) && !_session.View.IsGrabbed && !PartSpawnAnimator.IsAnimating(_session.View.transform);

    public bool BeginDrag(CameraMountRotationHandle handle, out Vector3 pivot, out Vector3 axis)
    {
        pivot = axis = Vector3.zero;
        if (!CanBeginDrag()) return false;
        _dragging = handle; _dragStart = _session.Part.CameraMountAngles;
        pivot = _session.Geometry.UpperPivot.position;
        axis = _session.View.transform.TransformDirection(handle.Axis == 0 ? Vector3.up :
            Quaternion.AngleAxis(_dragStart.x, Vector3.up) * Vector3.right).normalized;
        return true;
    }
    public void Drag(CameraMountRotationHandle handle, float degrees)
    {
        if (_dragging != handle) return;
        var angles = _dragStart; angles[handle.Axis] += degrees;
        if (_adjustments.Preview(_session, angles)) Refresh();
    }
    public void EndDrag(CameraMountRotationHandle handle)
    {
        if (_dragging != handle) return;
        _dragging = null; Commit(); Refresh();
    }
    private void Commit()
    {
        if (_bus != null && !string.IsNullOrEmpty(_id))
            _bus.Publish(new CommitCameraMountAdjustmentRequest { InstanceId = _id, Timestamp = DateTime.UtcNow });
    }
}
