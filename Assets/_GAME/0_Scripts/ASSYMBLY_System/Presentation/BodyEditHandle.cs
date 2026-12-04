using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public struct BodyDragFrame
{
    public BodyEditMode Mode;
    public BodyEditRegion Region;
    public BodyCustomizationState Start;
    public Vector3 Direction;
    public Vector3 Pivot;
    public float Units;
}

public sealed class BodyEditHandle : XRBaseInteractable
{
    [SerializeField, Range(0, 2)] private int axis;
    private BodyCustomizationView _owner;
    private IXRSelectInteractor _interactor;
    private Transform _attachPoint;
    private BodyDragFrame _frame;
    private Vector3 _startPoint, _startVector;
    private float _nextSample;
    public int Axis => axis;

    public void Configure(BodyCustomizationView owner) => _owner = owner;

    public override bool IsSelectableBy(IXRSelectInteractor interactor) => base.IsSelectableBy(interactor) &&
        _owner != null && _owner.CanStart(this);

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        if (_owner == null || !_owner.BeginDrag(this, out _frame)) return;
        _interactor = args.interactorObject;
        _attachPoint = _interactor.GetAttachTransform(this);
        _startPoint = _attachPoint.position;
        _startVector = Vector3.ProjectOnPlane(_startPoint - _frame.Pivot, _frame.Direction);
        if (_startVector.sqrMagnitude < .000001f)
            _startVector = Vector3.ProjectOnPlane(transform.position - _frame.Pivot, _frame.Direction);
        _nextSample = 0;
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase phase)
    {
        base.ProcessInteractable(phase);
        if (phase != XRInteractionUpdateOrder.UpdatePhase.Dynamic || _interactor == null || Time.unscaledTime < _nextSample) return;
        Sample();
        _nextSample = Time.unscaledTime + 1f / 30f;
    }

    private void Sample()
    {
        if (_interactor == null || _attachPoint == null || _owner == null) return;
        var point = _attachPoint.position;
        float amount;
        if (_frame.Mode == BodyEditMode.Rotate)
        {
            var vector = Vector3.ProjectOnPlane(point - _frame.Pivot, _frame.Direction);
            if (vector.sqrMagnitude < .000001f) return;
            amount = Vector3.SignedAngle(_startVector, vector, _frame.Direction);
        }
        else amount = Vector3.Dot(point - _startPoint, _frame.Direction) / _frame.Units;
        _owner.PreviewDrag(this, _frame, amount);
    }

    protected override void OnSelectExiting(SelectExitEventArgs args)
    {
        // XR may reset/reposition its attach transform during release. Freeze the last
        // visible preview in the first exit pass; never take a new release-time sample.
        _interactor = null;
        _attachPoint = null;
        base.OnSelectExiting(args);
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        _interactor = null;
        _attachPoint = null;
        _owner?.EndDrag(this);
        base.OnSelectExited(args);
    }

    protected override void OnDisable()
    {
        _interactor = null;
        _attachPoint = null;
        _owner?.EndDrag(this);
        base.OnDisable();
    }
}
