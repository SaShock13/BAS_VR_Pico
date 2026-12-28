using System;
using System.ComponentModel.Design;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Zenject;

public class SocketView : MountPoint
{
    //#region OLD


    private const string _validPreviewMaterialName = "GreenTrtansparent";
    private const string _invalidPreviewMaterialName = "FakeTransparentRed";

    private IEventBus _eventBus;  /// todo Как получить зависимости Zenject?????????

    public string SocketId => _socketId;
    public override string MountId => SocketId;
    public override PartType[] AcceptedTypes => AllowedTypes;
    public override DronePartView Owner => ParentView;

    public DronePartView ParentView { get { _parentView = GetComponentInParent<DronePartView>();return _parentView; } }

    //public string[] MatchPartIdlist;

    public PartType[] AllowedTypes;

    public Transform AttachPoint;
    private Rigidbody _rigidbody;
    private Collider _collider;
    private DronePartView _parentView;




    //public void Init(IEventBus eventBus, Clean_AssemblySystem assemblySystem)
    //{

    //    _eventBus = eventBus;
    //    _assemblySystem = assemblySystem;
    //}


    //private void Awake()
    //{
    //    //_socketInteractor.selectEntered.AddListener(OnSelectEntered);

    //    //_socketInteractor.hoverEntered.AddListener(OnHoverEntered);
    //    //_collider = GetComponent<Collider>();
    //    //_rigidbody = GetComponent<Rigidbody>();

    //    // hover only
    //    _socketInteractor.hoverEntered.AddListener(OnHoverEntered);
    //    _socketInteractor.hoverExited.AddListener(OnHoverExited);
    //}



    //private void OnDestroy()
    //{
    //    _socketInteractor.hoverEntered.RemoveListener(OnHoverEntered);
    //    _socketInteractor.hoverExited.RemoveListener(OnHoverExited);
    //}

    //private void OnHoverEntered(HoverEnterEventArgs args)
    //{
    //    DronePartView part =
    //        args.interactableObject.transform.GetComponent<DronePartView>();

    //    if (part == null)
    //        return;

    //    _hoveredPart = part;

    //    XRGrabInteractable grab =
    //        part.GetComponent<XRGrabInteractable>();

    //    if (grab != null)
    //    {
    //        grab.selectExited.AddListener(OnPartReleased);
    //    }

    //    Debug.Log($"Hover Enter: {part.InstanceId}");
    //}

    //private void OnHoverExited(HoverExitEventArgs args)
    //{
    //    DronePartView part =
    //        args.interactableObject.transform.GetComponent<DronePartView>();

    //    if (part == null)
    //        return;

    //    XRGrabInteractable grab =
    //        part.GetComponent<XRGrabInteractable>();

    //    if (grab != null)
    //    {
    //        grab.selectExited.RemoveListener(OnPartReleased);
    //    }

    //    if (_hoveredPart == part)
    //    {
    //        _hoveredPart = null;
    //    }

    //    Debug.Log($"Hover Exit: {part.InstanceId}");
    //}

    //private void OnPartReleased(SelectExitEventArgs args)
    //{
    //    if (_hoveredPart == null)
    //        return;

    //    Debug.Log($"Try Attach {_hoveredPart.InstanceId}");

    //    _parentView = GetComponentInParent<DronePartView>();
    //    var parentPartId = _parentView.InstanceId;
    //    var childPartId = _hoveredPart.GetComponent<DronePartView>().InstanceId;
    //    var socketId = SocketId;

    //    // запрос на аттач
    //    _eventBus.Publish(new PartSocketAttachRequest { PartInstanceId = parentPartId, AttachedPartId = childPartId, AttachedSocketId = socketId, Timestamp = DateTime.Now });


    //    //_assemblySystem.TryAttach(
    //    //    _socketId,
    //    //    _hoveredPart.InstanceId);

    //    XRGrabInteractable grab =
    //        _hoveredPart.GetComponent<XRGrabInteractable>();

    //    if (grab != null)
    //    {
    //        grab.selectExited.RemoveListener(OnPartReleased);
    //    }

    //    _hoveredPart = null;
    //} 
    //#endregion

    [Header("XR")]
    [SerializeField]
    private XRSocketInteractor _socketInteractor;

    [Header("Socket")]
    [SerializeField]
    private string _socketId;

    [SerializeField]
    private Transform _previewAnchor;

    [Header("Preview Materials")]
    [SerializeField]
    private Material _validPreviewMaterial;

    [SerializeField]
    private Material _invalidPreviewMaterial;

    private DronePartView _hoveredPart;

    private bool _isValidHover;

    private SocketPreviewSystem _previewSystem;

    private Clean_AssemblySystem _assemblySystem;
    private IDisposable _attachedSubscription;
    private Transform _scaleIsolation;
    private Transform _scaleSource;
    internal bool HasScaleIsolation => _scaleIsolation != null;
    


    public void Init(IEventBus eventBus, Clean_AssemblySystem assemblySystem)
    {

        _eventBus = eventBus;
        _assemblySystem = assemblySystem;
        // Cancel body scaling before the socket's rotation, so non-uniform body scale
        // cannot shear the mount, its hinge, or the camera installed on it.
        if (_scaleIsolation == null && AllowedTypes != null && Array.IndexOf(AllowedTypes, PartType.CameraMount) >= 0)
        {
            _scaleSource = transform.parent;
            if (_scaleSource != null)
            {
                var position = transform.localPosition;
                var rotation = transform.localRotation;
                var scale = transform.localScale;
                _scaleIsolation = new GameObject("CameraMountScaleIsolation").transform;
                _scaleIsolation.gameObject.layer = gameObject.layer;
                _scaleIsolation.SetParent(_scaleSource, false);
                _scaleIsolation.localPosition = position;
                transform.SetParent(_scaleIsolation, false);
                transform.localPosition = Vector3.zero;
                transform.localRotation = rotation;
                transform.localScale = scale;
                RefreshOwnerScale();
            }
        }
        _attachedSubscription?.Dispose();
        _attachedSubscription = _eventBus.Subscribe<PartSocketAttachedEvent>(OnPartAttached);
    }


    internal void RefreshOwnerScale()
    {
        if (_scaleIsolation == null || _scaleSource == null) return;
        var scale = _scaleSource.localScale;
        if (Mathf.Abs(scale.x) < 1e-6f || Mathf.Abs(scale.y) < 1e-6f || Mathf.Abs(scale.z) < 1e-6f) return;
        _scaleIsolation.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
    }

    private void Awake()
    {
        _validPreviewMaterial = Resources.Load<Material>("Materials/" +$"{_validPreviewMaterialName}");
        _invalidPreviewMaterial = Resources.Load<Material>("Materials/" +$"{_invalidPreviewMaterialName}");


        _previewSystem = new SocketPreviewSystem(
            _validPreviewMaterial,
            _invalidPreviewMaterial);

        _socketInteractor.showInteractableHoverMeshes = false;

        _socketInteractor.hoverEntered.AddListener(OnHoverEntered);
        _socketInteractor.hoverExited.AddListener(OnHoverExited);
    }

    
    private void OnDestroy()
    {
        _attachedSubscription?.Dispose();
        if (_socketInteractor != null)
        {
            _socketInteractor.hoverEntered.RemoveListener(OnHoverEntered);
            _socketInteractor.hoverExited.RemoveListener(OnHoverExited);
        }
        if (_hoveredPart != null)
        {
            _hoveredPart.RemoveHoveredSocket(this);
        }

        _previewSystem?.HidePreview();
    }

    private void OnHoverEntered(  /// todo должно быть в сокетИнтерактор скорее всего. 
        HoverEnterEventArgs args)
    {


        Debug.Log($"" +
            $"part {args.interactableObject.transform.name} " +
            $"is hovering over Socket {SocketId}  " +
            //$"on  {_parentView.transform.name}" +
            $"");
        DronePartView part =
            args.interactableObject.transform
                .GetComponent<DronePartView>();

        if (part == null)
            return;

        // ПРоверка если Обьект не в руке, не показывают превью. 
        if (!(args.interactableObject is XRGrabInteractable heldGrab) || !heldGrab.isSelected)
        {
            return;
        }



        if (!_assemblySystem.IsCompatibleWithSocket(part.InstanceId, this))
            return;

        if (_hoveredPart != null)
        {
            _hoveredPart.RemoveHoveredSocket(this);
        }

        _hoveredPart = part;
        part.AddHoveredSocket(this);


        _isValidHover =
            _assemblySystem.CanAttach(
                _hoveredPart.InstanceId,
                this);

        var localPose = _assemblySystem.GetCustomizedSocketPose(part.InstanceId, this);
        if (localPose.HasValue)
        {
            var pose = localPose.Value;
            _previewSystem.ShowPreview(part, new Pose(transform.TransformPoint(pose.position),
                transform.rotation * pose.rotation), _isValidHover);
        }
        else _previewSystem.ShowPreview(part, _previewAnchor, _isValidHover);
        _previewSystem.SetVisible(!part.HasZoneCandidate);

    }

    private void OnHoverExited(
        HoverExitEventArgs args)
    {
        DronePartView part =
            args.interactableObject.transform
                .GetComponent<DronePartView>();

        if (part == null)
            return;

        if (_hoveredPart == part)
        {
            // XR may end hover while delivering the last hand's release. Keep the candidate
            // for DronePartView.OnReleased, which rechecks proximity and compatibility.
            if (part.IsGrabbed) part.RemoveHoveredSocket(this);
            _hoveredPart = null;
        }

        if (_hoveredPart == null)
            _previewSystem.HidePreview();
    }

    internal bool CanAttachOnRelease(DronePartView part)
    {
        return part != null && isActiveAndEnabled && AttachPoint != null &&
            _eventBus != null && _assemblySystem != null &&
            (!(_socketInteractor is HoverOnlySocketInteractor mountInteractor) ||
                mountInteractor.IsMountCandidate(part.transform)) &&
            _assemblySystem.CanAttach(part.InstanceId, this);
    }

    internal void AttachOnRelease(DronePartView part)
    {
        _eventBus.Publish(new PartSocketAttachRequest
        {
            PartInstanceId = part.InstanceId,
            AttachedPartId = Owner.InstanceId,
            AttachedSocketId = SocketId,
            Timestamp = DateTime.UtcNow
        });
    }

    internal void SetPreviewVisible(bool visible) => _previewSystem?.SetVisible(visible);

    private void OnPartAttached(PartSocketAttachedEvent @event)
    {
        Debug.Log("ATTACH SUCCESS");

        _previewSystem.HidePreview();

    }




}
