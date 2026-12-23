using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed class PhotoTransformHandle : XRBaseInteractable
{
    private static readonly HashSet<Transform> Held = new();
    private Transform _target, _attach;
    private IXRSelectInteractor _interactor;
    private Vector3 _axis, _worldAxis, _point, _position, _vector;
    private Quaternion _rotation;
    private bool _rotate, _dragging;
    private float _nextSample;

    public void Configure(Transform target, Vector3 axis, bool rotate)
    { _target = target; _axis = axis; _rotate = rotate; }

    public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
        base.IsSelectableBy(interactor) && _target != null &&
        (_dragging ? ReferenceEquals(_interactor, interactor) : !Held.Contains(_target));

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        if (_target == null || !Held.Add(_target)) return;
        _dragging = true;
        _interactor = args.interactorObject;
        _attach = args.interactorObject.GetAttachTransform(this);
        _point = _attach.position;
        _position = _target.position;
        _rotation = _target.rotation;
        _worldAxis = _target.TransformDirection(_axis);
        _vector = Vector3.ProjectOnPlane(_point - _position, _worldAxis);
        if (_vector.sqrMagnitude < 0.00001f) _vector = Vector3.ProjectOnPlane(transform.position - _position, _worldAxis);
        _nextSample = 0;
    }

    public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase phase)
    {
        base.ProcessInteractable(phase);
        if (!_dragging || _attach == null || _target == null || phase != XRInteractionUpdateOrder.UpdatePhase.Dynamic ||
            Time.unscaledTime < _nextSample) return;
        _nextSample = Time.unscaledTime + 1f / 60f;
        if (_rotate)
        {
            var vector = Vector3.ProjectOnPlane(_attach.position - _position, _worldAxis);
            if (vector.sqrMagnitude > 0.00001f)
                _target.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(_vector, vector, _worldAxis), _worldAxis) * _rotation;
        }
        else _target.position = _position + _worldAxis * Mathf.Clamp(Vector3.Dot(_attach.position - _point, _worldAxis), -2f, 2f);
    }

    private void Release()
    {
        if (_dragging && _target != null) Held.Remove(_target);
        _dragging = false;
        _interactor = null;
        _attach = null;
    }
    protected override void OnSelectExiting(SelectExitEventArgs args) { Release(); base.OnSelectExiting(args); }
    protected override void OnDisable() { Release(); base.OnDisable(); }
}
