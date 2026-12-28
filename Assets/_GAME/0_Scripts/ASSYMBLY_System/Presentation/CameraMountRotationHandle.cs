using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[CanSelectMultiple(false)]
public sealed class CameraMountRotationHandle : XRBaseInteractable
{
    [SerializeField, Range(0, 1)] private int axis;
    private CameraMountAdjustmentView _owner;
    private IXRSelectInteractor _interactor;
    private Vector3 _pivot, _axis, _previous;
    private float _degrees;
    public int Axis => axis;
    public void Configure(CameraMountAdjustmentView owner) => _owner = owner;
    public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
        base.IsSelectableBy(interactor) && (_interactor == interactor || (_owner != null && _owner.CanBeginDrag()));

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        if (_owner == null || !_owner.BeginDrag(this, out _pivot, out _axis)) return;
        _interactor = args.interactorObject; _degrees = 0;
        _previous = Vector3.ProjectOnPlane(_interactor.GetAttachTransform(this).position - _pivot, _axis);
    }
    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase phase)
    {
        base.ProcessInteractable(phase);
        if (phase != XRInteractionUpdateOrder.UpdatePhase.Dynamic || _interactor == null || _owner == null) return;
        var current = Vector3.ProjectOnPlane(_interactor.GetAttachTransform(this).position - _pivot, _axis);
        if (current.sqrMagnitude < .000025f) return;
        if (_previous.sqrMagnitude >= .000025f)
        {
            _degrees += Vector3.SignedAngle(_previous, current, _axis);
            _owner.Drag(this, _degrees);
        }
        _previous = current;
    }
    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        _interactor = null; _owner?.EndDrag(this); base.OnSelectExited(args);
    }
    protected override void OnDisable()
    {
        _interactor = null; _owner?.EndDrag(this); base.OnDisable();
    }
}
