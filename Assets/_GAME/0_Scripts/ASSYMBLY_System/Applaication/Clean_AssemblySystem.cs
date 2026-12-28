using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Zenject;

public class Clean_AssemblySystem : IInitializable, IAssemblyQuery, IDisposable
{
    private readonly IEventBus _eventBus;
    private readonly IAppLogger _logger;
    private readonly IPartConfigRepository _configs;
    private readonly IPartFactory _factory;
    private readonly PartViewRegistry _viewRegistry;
    private readonly Transform _spawnPoint;
    private readonly ISocketResolver _socketResolver;
    private readonly ISaveService _saveService;
    private ISelectionService _selectionService;
    [Inject] IUserActivityService _userActivity;

    // ХРАНИЛИЩЕ СОСТОЯНИЙ
    private readonly Dictionary<string, PartDomainState> _parts = new Dictionary<string, PartDomainState>();

    // drone state
    private Dictionary<string, DroneDomainState> _drones = new Dictionary<string, DroneDomainState>();
    // drone persistent metadata
    private readonly Dictionary<string, DroneMetadata> _dronesMetadata = new();
    // drone computed
    private readonly Dictionary<string, DroneComputedState> _droneComputed = new();

    private readonly List<ElectricalWire> _electricalWires = new();
    private IDisposable _electricalWireSubscription;
    public IReadOnlyList<ElectricalWire> ElectricalWires => _electricalWires;

    private UndoRedoService _undoRedo;
    private DiContainer _container;
    private string DEFAULT_MATERIAL_ID = "PlasticMAt";
     private PartSpawnAnimator _spawnAnimator;
    private const string DEFAULT_PART_MATERIAL = "DefaultBlackMat";

    public Clean_AssemblySystem(
        IEventBus eventBus,
        IAppLogger logger,
        IPartConfigRepository configs,
        IPartFactory factory,
        PartViewRegistry viewRegistry,
        DiContainer container,
        ISocketResolver socketResolver,
        ISelectionService selectionService,
        PartSpawnAnimator partSpawnAnimator,
        ISaveService saveService)
    {
        _eventBus = eventBus;
        _logger = logger;
        _configs = configs;
        _factory = factory;
        _viewRegistry = viewRegistry;
        _container = container;
        _socketResolver = socketResolver;
        _selectionService = selectionService;
        _spawnAnimator = partSpawnAnimator;
        _saveService = saveService;
    }

    public void Initialize()
    {
        _eventBus.Subscribe<Clean_CreatePartRequestEvent>(OnCreateRequested);
        _eventBus.Subscribe<Clean_DeletePartRequest>(OnDeleteRequested);
        _eventBus.Subscribe<Clean_DuiblicatePartRequest>(OnDublicateRequested);
        _eventBus.Subscribe<PartSocketAttachRequest>(OnAttachRequested);
        _eventBus.Subscribe<PartZoneAttachRequest>(OnZoneAttachRequested);
        _eventBus.Subscribe<PartSocketDetachRequest>(OnDetachRequested);
        _eventBus.Subscribe<ApplyPartVisualCommand>(OnApplyPartVisual);
        _eventBus.Subscribe<PartTransformChangedEvent>(OnPartTransformChanged);


        _undoRedo = new UndoRedoService(
                   capture: BuildSaveData,
                   restore: RestoreHistoryAsync);

        _undoRedo.Initialize();

        
        SubscribesForSnapshots();
        _electricalWireSubscription = _eventBus.Subscribe<ElectricalWireRequest>(OnElectricalWireRequested);

        Debug.Log($"---------Application.persistentDataPath {Application.persistentDataPath}");
    }

    private void OnPartTransformChanged(PartTransformChangedEvent @event)  /// todo по несколько раз сохраняется. Нужно разделить события чтобы не дублировалось сохранение.
    {
        //var view = _viewRegistry.Get(@event.instanceId);

        //if (view == null)
        //    return;

        bool changed =
            Vector3.Distance(@event.StartPosition, @event.position) > 0.01f ||
            Quaternion.Angle(@event.StartRotation, @event.rotation) > 0.1f;

        if (!changed)
            return;

        var part = _parts[@event.instanceId];

        if (part.LifecycleState == PartLifecycleState.Installed)
            return;

        _userActivity.NotifyActivity();

        _undoRedo.Record();
    }



    /// <summary>
    /// Подписки на события при которых состояние сборки сохраняется для истории отмены
    /// </summary>
    private void SubscribesForSnapshots()
    {
        _eventBus.Subscribe<AssemblyChangedEvent>(OnPartChanged);  
        //_eventBus.Subscribe<Clean_PartDeletedEvent>(OnPartChanged);
        _eventBus.Subscribe<PartVisualChangedEvent>(OnPartChanged);

    }


    public bool CanWirePart(string id) =>
        !string.IsNullOrEmpty(id) && _parts.TryGetValue(id, out var part) &&
        part.isLoaded && ElectricalWire.Supports(part.Type) &&
        _viewRegistry.TryGet(id, out var view) && view.isActiveAndEnabled && !view.IsInPreflightPresentation;

    public bool HasElectricalWire(string first, string second)
    {
        foreach (var wire in _electricalWires)
            if (wire.Connects(first, second)) return true;
        return false;
    }

    private void OnElectricalWireRequested(ElectricalWireRequest request)
    {
        var first = request.FirstPartId;
        var second = request.SecondPartId;
        if (request.Disconnect)
        {
            if (_electricalWires.RemoveAll(wire => wire.Connects(first, second)) == 0) return;
        }
        else
        {
            if (first == second || !CanWirePart(first) || !CanWirePart(second) ||
                HasElectricalWire(first, second)) return;
            _electricalWires.Add(new ElectricalWire(first, second, request.FirstPortId, request.SecondPortId));
        }

        _userActivity.NotifyActivity();
        _undoRedo.Record();
        _eventBus.Publish(new ElectricalWiringChangedEvent());
    }

    private void CopyElectricalWires(AssemblySaveData result)
    {
        if (_electricalWires.Count == 0) return;
        var savedParts = new HashSet<string>();
        foreach (var part in result.Parts) savedParts.Add(part.InstanceId);
        foreach (var wire in _electricalWires)
            if (savedParts.Contains(wire.A.PartId) && savedParts.Contains(wire.B.PartId))
                result.Wires.Add(wire);
    }

    private void RestoreElectricalWires(AssemblySaveData data, Dictionary<string, PartDomainState> loaded)
    {
        if (data.Wires == null) return;
        foreach (var wire in data.Wires)
        {
            var a = wire.A.PartId;
            var b = wire.B.PartId;
            if (a == b || string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b) ||
                !loaded.TryGetValue(a, out var first) || !loaded.TryGetValue(b, out var second) ||
                !ElectricalWire.Supports(first.Type) || !ElectricalWire.Supports(second.Type) ||
                HasElectricalWire(a, b)) continue;
            _electricalWires.Add(wire);
        }
    }

    public void Undo()
    {
        _undoRedo.Undo();
    }

    public void Redo()
    {
        _undoRedo.Redo();
    }


    private void OnPartChanged(object _)
    {


        _undoRedo.Record();

    }




    private void OnAttachRequested(PartSocketAttachRequest request)
    {
        if (!_viewRegistry.TryGet(request.PartInstanceId, out var part) ||
            !_viewRegistry.TryGet(request.AttachedPartId, out var owner)) return;
        var socket = owner.GetSocket(request.AttachedSocketId);
        if (socket == null || !CanAttach(part.InstanceId, socket)) return;
        CommitMount(part, socket);
    }

    private void OnZoneAttachRequested(PartZoneAttachRequest request)
    {
        if (!_viewRegistry.TryGet(request.PartInstanceId, out var part) ||
            !_viewRegistry.TryGet(request.ParentInstanceId, out var owner)) return;
        var zone = owner.GetMountingZone(request.MountId);
        if (zone == null || !zone.isActiveAndEnabled ||
            !IsCanAttach(GetPartDomainState(part.InstanceId), zone)) return;

        if (!request.RestorePreviousPosition &&
            zone.TryProject(part, out var position, out var volume, out bool fits, out _) &&
            fits && !IntersectsInstalledPart(part, zone, volume))
        {
            CommitMount(part, zone, new Pose(position, Quaternion.identity));
        }
        else if (part.TryGetPreviousZonePose(zone, out var previous))
        {
            var relativeScale = zone.transform.worldToLocalMatrix *
                Matrix4x4.TRS(zone.transform.position, zone.transform.rotation, part.transform.lossyScale);
            var previousVolume = MountingBounds.Transform(part.LocalMountingBounds,
                Matrix4x4.TRS(previous.position, previous.rotation, Vector3.one) * relativeScale);
            if (!IntersectsInstalledPart(part, zone, previousVolume))
                CommitMount(part, zone, previous);
        }
    }

    private void CommitMount(DronePartView part, MountPoint mount, Pose? localPose = null)
    {
        var state = GetPartDomainState(part.InstanceId);
        if (state.LifecycleState == PartLifecycleState.Installed) return;

        bool isZone = mount is MountingZoneView;
        var parentId = mount.Owner.InstanceId;
        state.AttachToMount(parentId, mount.MountId, isZone);
        part.AttachTo(mount.transform);
        var targetPose = localPose ?? GetCustomizedMountPose(state, mount);
        if (targetPose.HasValue)
        {
            part.transform.localPosition = targetPose.Value.position;
            part.transform.localRotation = targetPose.Value.rotation;
        }
        if (state.Type == PartType.TopPlate)
            part.RefreshPlateStandoffs();

        RebuildDrones();
        var now = DateTime.Now;
        if (isZone)
            _eventBus.Publish(new PartFreeAttachedEvent { Timestamp = now, Position = part.transform.position });
        else
            _eventBus.Publish(new PartSocketAttachedEvent
            {
                Timestamp = now,
                Position = part.transform.position,
                PartInstanceId = part.InstanceId,
                AttachedPartId = parentId,
                AttachedSocketId = mount.MountId
            });
        _eventBus.Publish(new AssemblyChangedEvent { Timestamp = now });
        _userActivity.NotifyActivity();
    }

    internal Pose? GetCustomizedSocketPose(string instanceId, SocketView socket) =>
        TryGetPartDomainState(instanceId, out var state) ? GetCustomizedMountPose(state, socket) : null;

    private Pose? GetCustomizedMountPose(PartDomainState state, MountPoint mount)
    {
        if (state.HasBodyCustomization)
            return new Pose(state.BodyCustomization.Offset, Quaternion.Euler(state.BodyCustomization.EulerAngles));
        if (mount is not SocketView) return null;
        if (state.Type == PartType.PropellerCover)
            return new Pose(Vector3.zero, Quaternion.AngleAxis(state.PropellerCoverYaw, Vector3.up));
        if (ArmCoverScaleService.IsCover(state.Type) && GetPartDomainState(mount.Owner.InstanceId).Type == PartType.Arm)
            return new Pose(new Vector3(state.ArmCoverOffset, 0, 0), Quaternion.identity);
        return null;
    }

    internal bool TryFindMountingZone(DronePartView part, out MountingZoneView bestZone,
        out Vector3 bestPosition, out bool valid)
    {
        bestZone = null;
        bestPosition = default;
        valid = false;
        if (!TryGetPartDomainState(part.InstanceId, out var state) ||
            state.LifecycleState == PartLifecycleState.Installed ||
            !_mountingZonesByType.TryGetValue(state.Type, out var zones)) return false;

        float closest = float.PositiveInfinity;
        Bounds bestVolume = default;
        bool singleEsc = state.Type == PartType.Esc && _configs.Get(state.PartId).EscMotorChannels == 1;
        foreach (var zone in zones)
        {
            if (zone == null || !zone.isActiveAndEnabled ||
                (!singleEsc && !string.IsNullOrEmpty(zone.MotorSocketId)) ||
                !zone.TryProject(part, out var position, out var volume, out bool fits, out float distance) ||
                distance >= closest || !IsCanAttach(state, zone)) continue;
            closest = distance;
            bestZone = zone;
            bestPosition = position;
            bestVolume = volume;
            valid = fits;
        }

        if (bestZone == null) return false;
        valid = valid && !IntersectsInstalledPart(part, bestZone, bestVolume);
        return true;
    }

    private readonly Dictionary<PartType, HashSet<MountingZoneView>> _mountingZonesByType = new();

    internal void RegisterZoneOwner(DronePartView view)
    {
        foreach (var zone in view.MountingZones)
        {
            if (zone == null || zone.AcceptedTypes == null) continue;
            foreach (var type in zone.AcceptedTypes)
            {
                if (!_mountingZonesByType.TryGetValue(type, out var zones))
                    _mountingZonesByType.Add(type, zones = new HashSet<MountingZoneView>());
                zones.Add(zone);
            }
        }
    }

    internal void UnregisterZoneOwner(DronePartView view)
    {
        foreach (var zone in view.MountingZones)
        {
            if (zone == null || zone.AcceptedTypes == null) continue;
            foreach (var type in zone.AcceptedTypes)
                if (_mountingZonesByType.TryGetValue(type, out var zones))
                    zones.Remove(zone);
        }
    }

    private bool IntersectsInstalledPart(DronePartView part, MountingZoneView zone, Bounds volume)
    {
        var worldToZone = zone.transform.worldToLocalMatrix;
        TryGetPartDomainState(part.InstanceId, out var state);
        foreach (var installed in _parts.Values)
        {
            if (installed.LifecycleState != PartLifecycleState.Installed ||
                (state != null && DroneAssemblyRules.AllowsZoneOverlap(state.Type, installed.Type)) ||
                installed.InstanceId == part.InstanceId || installed.InstanceId == zone.Owner.InstanceId ||
                !_viewRegistry.TryGet(installed.InstanceId, out var obstacle) || !obstacle.HasMountingBounds ||
                obstacle.transform.IsChildOf(part.transform)) continue;
            var obstacleVolume = MountingBounds.Transform(obstacle.LocalMountingBounds,
                worldToZone * obstacle.transform.localToWorldMatrix);
            if (MountingBounds.Overlaps(volume, obstacleVolume)) return true;
        }
        return false;
    }

    private void OnDetachRequested(PartSocketDetachRequest request)
    {
        if (!TryGetPartDomainState(request.PartInstanceId, out var partDomain) ||
            partDomain.LifecycleState != PartLifecycleState.Installed ||
            !_viewRegistry.TryGet(partDomain.InstanceId, out var partView)) return;

        bool wiringChanged = DisconnectDetachedPart(partView);
        partDomain.Detach();
        partView.Detach();

        // Пересчитываем дроны
        RebuildDrones();
        if (wiringChanged)
        {
            _undoRedo.Record();
            _eventBus.Publish(new ElectricalWiringChangedEvent());
        }

        _eventBus.Publish(new PartSocketDetachedEvent() { Timestamp = DateTime.Now, Position = partView.transform.position });

        _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)

        //_eventBus.Publish(new AssemblyChangedEvent { Timestamp = DateTime.Now });  // для Снапшота
    }

    private bool DisconnectDetachedPart(DronePartView part)
    {
        if (_electricalWires.Count == 0) return false;
        var detached = new HashSet<string>();
        foreach (var child in part.GetComponentsInChildren<DronePartView>(true))
            detached.Add(child.InstanceId);
        return _electricalWires.RemoveAll(wire =>
            wire.OtherPart(part.InstanceId) != null ||
            detached.Contains(wire.A.PartId) != detached.Contains(wire.B.PartId)) > 0;
    }



    public bool IsInHands(DronePartView part)
    {
        if (part == null)
            return false;

        XRGrabInteractable grab =
            part.GetComponent<XRGrabInteractable>();

        if (grab == null)
            return false;

        return grab.isSelected;
    }


    /// <summary>
    /// Публичный метод проверки совместимости
    /// </summary>
    /// <param name="instanceId"></param>
    /// <param name="socketView"></param>
    /// <returns></returns>

    public bool CanAttach(string instanceId, SocketView socketView)
    {
        return TryGetPartDomainState(instanceId, out var state) &&
            state.LifecycleState != PartLifecycleState.Installed &&
            !IsSocketOccupied(socketView.Owner.InstanceId, socketView.SocketId) &&
            IsCanAttach(state, socketView);
    }

    public bool IsCompatibleWithSocket(string instanceId, SocketView socketView)
    {
        return TryGetPartDomainState(instanceId, out var state) && IsCanAttach(state, socketView);
    }

    public bool IsSocketOccupied(string AttachedPartInstanceId, string socketId) // todo   оптимизировать проверку
    {
        return _parts.Values.Any(p =>
            p.AttachedPartInstanceId == AttachedPartInstanceId &&
            p.AttachedSocketId == socketId);
    }

    /// <summary>
    /// пРОХОДИМ ПО ВСЕМ ТИПАМ СОКЕТА, Если хоть один совпадает = true
    /// </summary>
    /// <param name="partDomain"></param>
    /// <param name="attachedSocket"></param>
    /// <returns></returns>
    private bool IsCanAttach(PartDomainState partDomain, MountPoint mount)
    {
        if (partDomain.Type == DroneAssemblyRules.RootPartType || !AcceptsPartType(mount, partDomain.Type)) return false;
        if (mount is MountingZoneView zone && !string.IsNullOrEmpty(zone.MotorSocketId) &&
            _configs.Get(partDomain.PartId).EscMotorChannels != 1) return false;
        var parentId = mount.Owner.InstanceId;
        for (int depth = 0; !string.IsNullOrEmpty(parentId) && depth < _parts.Count; depth++)
        {
            if (parentId == partDomain.InstanceId) return false;
            if (!_parts.TryGetValue(parentId, out var parent)) return false;
            parentId = parent.AttachedPartInstanceId;
        }
        return string.IsNullOrEmpty(parentId);
    }

    private static bool AcceptsPartType(MountPoint mount, PartType type) =>
        mount.AcceptedTypes != null && Array.IndexOf(mount.AcceptedTypes, type) >= 0;

    private void OnDublicateRequested(Clean_DuiblicatePartRequest @event)
    {
        DublicatePart(@event.InstanceId);
    }

    private void OnApplyPartVisual(ApplyPartVisualCommand command)
    {
        var partState = GetPartDomainState(command.InstanceId);


        if (_configs.Get(partState.PartId).HasConstantMaterial) return;

        partState.SetVisual(command.Visual);

        _eventBus.Publish(new PartVisualChangedEvent(
            command.InstanceId,
            command.Visual
        ));

        _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)
    }

    private void OnDeleteRequested(Clean_DeletePartRequest @event)
    {
        //Debug
            var domainState = GetPartDomainState(@event.InstanceId);
        if(domainState!= null)
        {
            _viewRegistry.TryGet(@event.InstanceId, out var view);
            var name = view.name;



            Debug.Log($"DDDDDDDDDDDOnDeleteRequested {name}  - Domain found == {domainState != null} ");
            DeletePart(@event.InstanceId);
            _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)
        }
        else Debug.Log($"domainState == null {this}");

    }

    private void OnCreateRequested(Clean_CreatePartRequestEvent @event)
    {
        Debug.Log($"_repository {_configs!=null}");
        Debug.Log($"@event PartId {@event.PartId != null}");
        CreatePartAsync(@event.PartId, @event.WorldPosition, @event.WorldScale, @event.MenuCellHeight);

        Debug.Log($"000000  Возврат в OnCreateRequested {this}");
    }

    public void Dispose()
    {
        _electricalWireSubscription?.Dispose();
    }




    // доступа к состоянию
    public PartDomainState GetPartDomainState(string instanceId)
    {
        return _parts[instanceId];
    }

    public PartDomainState GetUninstalledPartByType(PartType type)
    {
        foreach (var part in _parts.Values)
        {
            if (part.Type == type &&
                !(part.LifecycleState == PartLifecycleState.Installed))
            {
                return part;
            }
        }

        return null;
    }

    public bool HasPartOfType(PartType type)
    {
        foreach (var part in _parts.Values)
            if (part.Type == type)
                return true;
        return false;
    }

    internal bool HasPartAttachedToFreePart(PartType type, PartType parentType)
    {
        foreach (var part in _parts.Values)
        {
            if (part.Type == type && TryGetPartDomainState(part.AttachedPartInstanceId, out var parent) &&
                parent.Type == parentType && parent.LifecycleState == PartLifecycleState.Free)
                return true;
        }
        return false;
    }

    public DroneDomainState GetDroneDomainState(string instanceId)
    {
        return _drones[instanceId];
    }

    public bool TryGetPartDomainState(string instanceId, out PartDomainState part)
    {
        part = null;
        return !string.IsNullOrEmpty(instanceId) && _parts.TryGetValue(instanceId, out part);
    }

    public bool TryGetDroneForPart(string partInstanceId, out DroneDomainState drone)
    {
        drone = null;
        return TryGetPartDomainState(partInstanceId, out var part)
            && !string.IsNullOrEmpty(part.DroneId)
            && _drones.TryGetValue(part.DroneId, out drone)
            && drone.partInstanseIds.Contains(partInstanceId);
    }


    public DronePartView GetViewById(string id)
    {
        _viewRegistry.TryGet(id, out var view);
        return view;
    }


    internal void RemoveDrone(string instanceId, bool animatedTransfer = false)
    {
        _drones.Remove(instanceId);

        DeletePart(instanceId, animatedTransfer);
        _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)
        RebuildDrones();
    }


    #region DroneRebuild

    public void RebuildDrones() /// todo Оптимизировать .Сделать кэш для быстрого поиска
    {


        _drones.Clear();
        _droneComputed.Clear();

        foreach (var part in _parts.Values)
            part.DroneId = null;

        _childrenByParent.Clear();
        foreach (var part in _parts.Values)
        {
            if (string.IsNullOrEmpty(part.AttachedPartInstanceId)) continue;
            if (!_childrenByParent.TryGetValue(part.AttachedPartInstanceId, out var children))
                _childrenByParent.Add(part.AttachedPartInstanceId, children = new List<PartDomainState>());
            children.Add(part);
        }
        HashSet<string> visited = new();

        int autoNameIndex = 0;

        foreach (var part in _parts.Values)
        {



            // A detached bottom plate is the stable drone root.
            if (part.Type != DroneAssemblyRules.RootPartType)
                continue;

            if (part.AttachedPartInstanceId != null)
                continue;

            if (visited.Contains(part.InstanceId))
                continue;

            // STABLE ID
            string droneId = part.InstanceId;

            DroneDomainState drone =
                new(droneId);

            BuildDroneRecursive(
                rootPart: part,
                drone: drone,
                visited: visited);

            // записываем droneId деталям
            foreach (var partId in drone.partInstanseIds)
            {
                _parts[partId].DroneId = droneId;
            }

            _drones.Add(droneId, drone);

            EnsureMetadataExists(
                droneId,
                autoNameIndex++);

            //EnsureRuntimeExists(droneId);

            RecalculateComputed(drone);


        }


        _eventBus.Publish(new DronesRebuiltEvent());
    }

    public void RenameDrone(
        string droneId,
        string newName)
    {

            Debug.Log($"0000000TRY RenameDrone {this}");
        if (_dronesMetadata.TryGetValue(droneId, out var metadata))
        {
            metadata.Name = newName;


            Debug.Log($"000000000RenameDrone {this}");
        }
    }

    public string GetDroneName(string droneId)
    {
        if (_dronesMetadata.TryGetValue(droneId, out var metadata))
            return metadata.Name;

        return "Unknown";
    }

    public DroneComputedState GetComputed(string droneId)
    {
        _droneComputed.TryGetValue(droneId, out var computed);

        return computed;
    }

    private readonly Dictionary<string, List<PartDomainState>> _childrenByParent = new();

    private void BuildDroneRecursive(
        PartDomainState rootPart,
        DroneDomainState drone,
        HashSet<string> visited)
    {
        if (visited.Contains(rootPart.InstanceId))
            return;

        visited.Add(rootPart.InstanceId);

        drone.partInstanseIds.Add(rootPart.InstanceId);

        if (_childrenByParent.TryGetValue(rootPart.InstanceId, out var children))
            foreach (var child in children) BuildDroneRecursive(child, drone, visited);
    }

    #endregion

    #region COMPUTED

    private void RecalculateComputed(
        DroneDomainState drone)
    {
        DroneComputedState computed =
            new()
            {
                DroneId = drone.InstanceId
            };

        float totalMass = 0f;
        float totalThrust = 0f;

        foreach (var partId in drone.partInstanseIds)
        {
            PartDomainState part = _parts[partId];

            var config = _configs.Get(part.PartId);

            //if (!_configMap.TryGetValue(
            //        part.PartId,
            //        out var config))
            //{
            //    continue;
            //}

            totalMass += config.Mass;

            //if (part.Type == PartType.Motor)
            //{
            //    totalThrust += config.MaxThrust;
            //}
        }

        computed.TotalMass = totalMass;
        computed.TotalThrust = totalThrust;

        if (totalMass > 0.01f)
        {
            computed.PowerToWeight =
                totalThrust / totalMass;
        }

        _droneComputed[drone.InstanceId] = computed;
    }

    #endregion

    #region METADATA

    private void EnsureMetadataExists(
        string droneId,
        int autoIndex)
    {
        if (_dronesMetadata.ContainsKey(droneId))
            return;

        DroneMetadata metadata =
            new()
            {
                DroneId = droneId,
                Name = $"Drone_{autoIndex}"
            };

        _dronesMetadata.Add(droneId, metadata);
    }

    #endregion

    //#region RUNTIME

    //private void EnsureRuntimeExists(
    //    string droneId)
    //{
    //    if (_runtime.ContainsKey(droneId))
    //        return;

    //    DroneRuntimeState runtime =
    //        new()
    //        {
    //            DroneId = droneId
    //        };

    //    _runtime.Add(droneId, runtime);
    //}

    //#endregion

    #region DEBUG

    private void DebugDrone(
        DroneDomainState drone)
    {
        string name =
            GetDroneName(drone.InstanceId);

        DroneComputedState computed =
            GetComputed(drone.InstanceId);

        Debug.Log(
            $"0000000000DRONE: {name}");

        Debug.Log(
            $"0000000Mass: {computed.TotalMass}");

        Debug.Log(
            $"00000000000Thrust: {computed.TotalThrust}");

        Debug.Log(
            $"00000000PTW: {computed.PowerToWeight}");

        foreach (var partId in drone.partInstanseIds)
        {
            Debug.Log(
                $"0000000000000PART: {partId}");
        }
    }
     

    //private void BuildDroneRecursive(
    //PartDomainState rootPart,
    //DroneDomainState drone,
    //HashSet<string> visited)
    //{
    //    if (visited.Contains(rootPart.InstanceId))
    //        return;

    //    visited.Add(rootPart.InstanceId); 

    //    drone.partInstanseIds.Add(rootPart.InstanceId);




    //    //part.RootInstanceId = rootPart.InstanceId; // задаем корневую деталь всем. НЕ ПРАВИЛЬНО РАБОТАЕТ
    //    //rootPart.DroneId = drone.InstanceId;

    //    //Debug.Log($"!!!!!!!! PArt {rootPart.InstanceId} is in drone {drone.InstanceId}");

    //    // ИЩЕМ ДЕТЕЙ
    //    foreach (var part in _parts.Values)
    //    {

    //        if (part.AttachedPartInstanceId ==
    //            rootPart.InstanceId)
    //        {
    //            BuildDroneRecursive(
    //                part,
    //                drone,
    //                visited);
    //        }

    //    }
    //}
    //private void CalculateDroneStats(
    //    DroneDomainState drone)
    //{
    //    float mass = 0f;

    //    Debug.Log($"+++CalculateDroneStats {this}");

    //    foreach (var partInstanseId in drone.partInstanseIds)
    //    {

    //        Debug.Log($"+++partId {partInstanseId}");
    //        var domain = _parts[partInstanseId];
    //        var config = _configs.Get(domain.PartId);
    //        mass += config.Mass;
    //    }

    //    drone.TotalMass = mass;
        

    //    Debug.Log($"+++drone.TotalMass {drone.TotalMass}");
    //} 

    #endregion


    #region CRUD
    public void RegisterScenePrototype(GameObject go, PartConfig config)
    {
        if (go == null || config == null || go.GetComponent<DronePartView>() != null) return;
        string id = Guid.NewGuid().ToString();
        var visual = new PartVisualProperties { MaterialId = DEFAULT_MATERIAL_ID, Smoothness = .5f, Color = Color.white };
        var state = new PartDomainState(id, config.PartId, config.PartType, visual) { isLoaded = true };
        _parts.Add(id, state);
        var view = go.AddComponent<DronePartView>();
        _container.InjectGameObject(go);
        view.Init(id, _eventBus, config.HasConstantMaterial);
        _viewRegistry.Register(id, go);
        view.ApplyVisualCommitted(visual);
        RebuildDrones();
        _eventBus.Publish(new Clean_PartCreatedEvent { InstanceId = id, GameObject = go, Timestamp = DateTime.UtcNow });
    }

    private async Task CreatePartAsync(string partId, Vector3 spawnPosition, Vector3? worldScale = null, float? menuCellHeight = null)
    {
        // 1. Генерация ID экземпляра
        string instanceId = System.Guid.NewGuid().ToString();

        // 3. Получение конфигурации
        PartConfig config = _configs.Get(partId);



        // 2. Создание доменного состояния

        var defaultVisual = new PartVisualProperties() {MaterialId = DEFAULT_MATERIAL_ID, Smoothness = 0.5f , Color = Color.white };

        PartDomainState domainState = new PartDomainState(instanceId, partId, config.PartType , defaultVisual);
        _parts.Add(instanceId, domainState);

        // Дефолтные пока. todo
        Vector3 defaultSpawnPos = Vector3.zero;
        var defaultSpawnRot = Quaternion.identity;

        //4.Создание Unity - объекта
        GameObject go = await _factory.CreateFromAddressables(
            config,
            spawnPosition,
            defaultSpawnRot
        );

        //GameObject go = _factory.Create(
        //    config,
        //    Vector3.zero,
        //    Quaternion.identity
        //);




        // The factory creates an unparented instance: local scale is its world scale.
        if (worldScale.HasValue) go.transform.localScale = worldScale.Value;

        // 5. Инициализация и связь Unity ↔ Domain
        var view = go.AddComponent<DronePartView>();

        // Zenject Зависимости прокидывает
       _container.InjectGameObject(go);


        view.Init(instanceId,_eventBus, config.HasConstantMaterial);


        Debug.Log($"mmmmmmmmmDomainColor {domainState.VisualProperties.Color}");

        view.ApplyVisualCommitted(domainState.VisualProperties);

        // 6. Уведомление


        Debug.Log($"!!!!!!!instanceId {instanceId} go {go!= null} message {this} ");

        _viewRegistry.Register(instanceId, go);

        domainState.isLoaded = true;


        RebuildDrones();
        _spawnAnimator.Play( go.transform, spawnPosition, () =>
            {
                if (go != null) _eventBus.Publish(new AssemblyGeometryChangedEvent());
                Debug.Log($"Анимация появления завершена: {instanceId}");
            }, menuCellHeight);


        _eventBus.Publish(new Clean_PartCreatedEvent { InstanceId = instanceId, GameObject = go, Timestamp = DateTime.Now });  /// TOdo не успевает видимо создать GO или что то не так и уже снапшот делает.
        _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)
    }

    // todo оптимизировать евенты для сохранений
    private void DeletePart(string instanceId, bool animatedTransfer = false)  // !!!!!!!todo Удаление делать также всех дочерних !!!! И  домены и вью. Желательно Ао доменным связям а не по вью-родительским.
    {

        _viewRegistry.TryGetAllChildrenIds(instanceId, out List<string> allChildIds);


        Debug.Log($"ddddddddballChildIds.Count {allChildIds.Count}");
        foreach (var child in allChildIds)
        {
            //debug
            _viewRegistry.TryGet(child, out var view);
            var name = view.name;

            var domainState = GetPartDomainState(child);

            Debug.Log($"DDDDDDDDDDD child  {name} - Domain found == {domainState  != null} ");


        }

        foreach (string childId in allChildIds)
        {
            var domainState = GetPartDomainState(childId);

            if (domainState != null)
            {
                //debug
                _viewRegistry.TryGet(childId, out var view);
                var name = view.name;

                _parts.Remove(childId);
                _electricalWires.RemoveAll(wire => wire.OtherPart(childId) != null);
                _logger.Log($"DDDDDDDDDDD RealDeleted {name} Domain");

               
                
                var deletedPosition = view.transform.position;
                var deletedScale = view.transform.lossyScale;
                var localBounds = new Bounds();
                bool hasBounds = false;
                view.EncapsulateOwnGeometry(view.transform, ref localBounds, ref hasBounds);
                var worldBounds = hasBounds ? MountingBounds.Transform(localBounds, view.transform.localToWorldMatrix) : default;
                float visualSize = hasBounds ? Mathf.Max(worldBounds.size.x, worldBounds.size.y, worldBounds.size.z) : 0f;
                if (hasBounds) deletedPosition = worldBounds.center;
                _viewRegistry.Remove(childId);
                Debug.Log($"DDDDDDDDDDD RealDeleted {name}  VIEW");




                Debug.Log($"message {this}");
                // todo Обработка ошибок
                _eventBus.Publish(new Clean_PartDeletedEvent { InstanceId = childId, Position = deletedPosition, Scale = deletedScale, VisualSize = visualSize, AnimatedTransfer = animatedTransfer, Timestamp = DateTime.Now });
            }
            else
            {
                _eventBus.Publish(new Clean_PartCantBeDeletedEvent { InstanceId = instanceId, Timestamp = DateTime.Now });

            }

        }

        // Пересчитываем дроны
        RebuildDrones();

        _eventBus.Publish(new AssemblyChangedEvent { Timestamp = DateTime.Now });  // для Снапшота

        _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)
    }

    private async void DublicatePart(string instanceId)
    {

        if (!_viewRegistry.TryGet(instanceId, out var sourceView))
            return;

        const float duplicateLiftHeight = 0.2f;
        Vector3 effectOrigin = sourceView.transform.position;
        Vector3 spawnPos = effectOrigin + Vector3.up * duplicateLiftHeight;
        Vector3 effectBase = sourceView.HasMountingBounds
            ? sourceView.transform.TransformPoint(sourceView.LocalMountingBounds.center)
            : effectOrigin;
        Quaternion spawnRot = sourceView.transform.rotation;
        Vector3 spawnScale = PartSpawnAnimator.GetStableWorldScale(sourceView.transform);

        // 1. Генерация ID экземпляра
        string dublicateInstanceId = Guid.NewGuid().ToString();


        var oldDomain = GetPartDomainState(instanceId);
        var partId = oldDomain.PartId;

        // 3. Получение конфигурации
        PartConfig config = _configs.Get(partId);

        // 2. Создание доменного состояния
        PartDomainState domainState = new PartDomainState(dublicateInstanceId, partId, config.PartType, oldDomain.VisualProperties);
        domainState.SetArmCoverOffset(oldDomain.ArmCoverOffset);
        domainState.SetPropellerCoverYaw(oldDomain.PropellerCoverYaw);
        domainState.SetCameraMountAngles(oldDomain.CameraMountAngles);
        if (oldDomain.HasBodyCustomization) domainState.SetBodyCustomization(oldDomain.BodyCustomization);


        _parts.Add(dublicateInstanceId, domainState);

        


        // 4. Создание Unity-объекта
        GameObject go = await _factory.CreateFromAddressables(
            config,
            spawnPos,
            spawnRot
        );

        go.name = sourceView.transform.name + "_Clone";
        go.transform.localScale = spawnScale;



        // 5. Инициализация и связь Unity ↔ Domain
        var view = go.AddComponent<DronePartView>();

        // Zenject Зависимости прокидывает
        _container.InjectGameObject(go);


        view.Init(dublicateInstanceId, _eventBus, config.HasConstantMaterial);
        if (go.TryGetComponent<CameraMountGeometry>(out var cameraMount))
        {
            cameraMount.ApplyAngles(domainState.CameraMountAngles);
            view.RefreshGeometryBounds();
        }
        if (domainState.HasBodyCustomization && go.TryGetComponent<CustomizableBody>(out var customBody))
        {
            customBody.ApplyShape(domainState.BodyCustomization);
            customBody.CommitGeometry();
        }

        _viewRegistry.Register(dublicateInstanceId, go); // Обязательно регистрировать

        // Пересчитываем дроны
         RebuildDrones(); // todo А надо ли ???

        domainState.isLoaded = true; /// Обязательно помечать, иначе не запишется в SaveData

        // Применяем визуал domain на view
        view.ApplyVisualCommitted(domainState.VisualProperties);

        // 6. Уведомление
        _eventBus.Publish(new Clean_PartCreatedEvent { InstanceId = dublicateInstanceId, GameObject = go, Timestamp = DateTime.Now });
        _eventBus.Publish(new PartDublicatedEvent
        {
            Position = go.transform.position,
            EffectBasePosition = effectBase,
            LiftHeight = duplicateLiftHeight,
            Timestamp = DateTime.Now
        });
        _userActivity.NotifyActivity(); // регистрация активности пользователя (для системы подсказок)
    }

    #endregion


    #region Сохранения/Загрузка сцены

    public void Save()
    {
        var saveData = BuildSaveData();
        _saveService.Save(saveData);
    }

    public void Load()
    {
        var saveData = _saveService.Load();

        if (saveData == null)
        {
            Debug.LogWarning("Nothing to load");
            return;
        }

        LoadSaveData(saveData);

    }

    #endregion

    #region Build/LoadData

    public AssemblySaveData BuildSaveData() 
    {
        var result = new AssemblySaveData();



        foreach (var state in _parts.Values)
        {
            if (!state.isLoaded) continue;

            DronePartView view;

            if (!_viewRegistry.TryGet(state.InstanceId, out view))
                throw new InvalidOperationException("Missing loaded part view: " + state.InstanceId);

            var data = PartMapper.ToSaveData(state, view.transform);

            result.Parts.Add(data);
        }

        CopyElectricalWires(result);
        return result;
    }

    public AssemblySaveData BuildSaveDataForDrone(string droneId)
    {
        var result = new AssemblySaveData();

        DroneDomainState drone = _drones[droneId];

        foreach (string partId in drone.partInstanseIds)
        {
            PartDomainState state = _parts[partId];

            if (!state.isLoaded)
                continue;

            if (!_viewRegistry.TryGet(state.InstanceId, out DronePartView view))
                continue;

            var data = PartMapper.ToSaveData(
                state,
                view.transform);

            result.Parts.Add(data);
        }

        CopyElectricalWires(result);
        return result;
    }


    public void LoadSaveData(AssemblySaveData saveData)
    {
        LoadSaveData(saveData, true);
    }


    //public async void LoadSaveData(AssemblySaveData saveData, bool clearBeforeLoad = true)
    //{

    //    if (saveData == null)
    //        throw new ArgumentNullException(nameof(saveData));

    //    // 0  -  если нужно очищаем
    //    if (clearBeforeLoad) ClearCurrentAssembly(); 

    //    // 1
    //    var domains = BuildDomain(saveData);

    //    // 2
    //    var views = await CreateViews(domains);

    //    // 3
    //    BindDomain(domains);

    //    // 4
    //    ApplyState(saveData, views);

    //    // 5
    //    PostInitialize();
    //}

    /// <summary>
    /// Метод загрузки для конструктора - с очищением сцены
    /// </summary>
    /// <param name="saveData"></param>
    /// <param name="clearBeforeLoad"></param>
    public async void LoadSaveData(
    AssemblySaveData saveData,
    bool clearBeforeLoad = true)
    {
        await InternalLoad(
            saveData,
            clearBeforeLoad,
            postInitialize: true);
    }

    public async System.Threading.Tasks.Task RestoreProjectAsync(AssemblySaveData data)
    {
        await InternalLoad(data, true, true);
        _undoRedo.Initialize();
    }

    /// <summary>
    /// Метод загрузки для Гаража, Аддитивно
    /// </summary>
    /// <param name="saveData"></param>
    /// <param name="spawnPosition"></param>
    /// <param name="postInitialize"></param>
    /// <returns></returns>
    public async Awaitable<Transform> SpawnAssembly(
    AssemblySaveData saveData,
    Vector3 spawnPosition,
    bool postInitialize = false)
    {
        AssemblySaveData clone =
            CloneSave(saveData);

        //MoveAssembly(
        //    clone,
        //    spawnPosition);        

        await InternalLoad(
            clone,
            clearBeforeLoad: false,
            postInitialize: postInitialize);

        var rootPart =
       FindRootPart(clone);

        _viewRegistry.TryGet(
            rootPart.InstanceId,
            out DronePartView rootView);

        rootView.transform.position =
            spawnPosition;
        rootView.transform.localRotation = Quaternion.identity;

        return rootView.transform;
    }

    private Transform GetDroneRootTransform(string droneId)
    {
        var view = GetViewById(droneId);
        return view.transform;
    }

    /// <summary>
    /// Вызывать после создания пачки дронов. Чтобы не пересчитывать каждый раз
    /// </summary>
    public void FinishBatchLoad()
    {
        PostInitialize();
    }


    // History retains live objects and only changes properties that differ.
    private async Task RestoreHistoryAsync(AssemblySaveData target)
    {
        var current = BuildSaveData().Parts.ToDictionary(p => p.InstanceId);
        var desired = target.Parts.ToDictionary(p => p.InstanceId);
        var removed = new HashSet<string>();
        foreach (var old in current.Values)
            if (!desired.TryGetValue(old.InstanceId, out var next) ||
                old.PartId != next.PartId || old.Type != next.Type)
                removed.Add(old.InstanceId);

        var created = new Dictionary<string, PartDomainState>();
        foreach (var next in target.Parts)
            if (!current.ContainsKey(next.InstanceId) || removed.Contains(next.InstanceId))
                created.Add(next.InstanceId, PartMapper.ToDomain(next));

        var moved = new HashSet<string>();
        foreach (var next in target.Parts)
        {
            if (created.ContainsKey(next.InstanceId)) { moved.Add(next.InstanceId); continue; }
            var old = current[next.InstanceId];
            if (!SameMount(old, next) ||
                (!string.IsNullOrEmpty(old.AttachedPartId) && removed.Contains(old.AttachedPartId)))
            {
                moved.Add(next.InstanceId);
                if (_viewRegistry.TryGet(next.InstanceId, out var view)) view.Detach();
            }
        }
        foreach (var id in removed)
        {
            if (_viewRegistry.TryGet(id, out var view))
            {
                UnregisterZoneOwner(view);
                view.gameObject.SetActive(false);
            }
            _viewRegistry.Remove(id);
            _parts.Remove(id);
        }
        await CreateViews(created);
        BindDomain(created);

        bool topology = removed.Count > 0 || created.Count > 0 || moved.Count > 0;
        bool geometry = topology;
        bool standoffs = topology;
        var visuals = new List<PartSaveData>();
        foreach (var next in target.Parts)
        {
            bool fresh = created.ContainsKey(next.InstanceId);
            current.TryGetValue(next.InstanceId, out var old);
            var view = GetViewById(next.InstanceId);
            bool pose = fresh || moved.Contains(next.InstanceId) || !SameTransform(old.Transform, next.Transform);
            bool shape = fresh || old.HasBodyCustomization != next.HasBodyCustomization ||
                !old.BodyCustomization.Equals(next.BodyCustomization);
            bool visual = fresh || !old.VisualProperties.Equals(next.VisualProperties);
            bool articulation = fresh || old.CameraMountAngles != next.CameraMountAngles;
            bool metadata = fresh || old.ArmCoverOffset != next.ArmCoverOffset ||
                old.PropellerCoverYaw != next.PropellerCoverYaw || articulation;
            if (fresh || moved.Contains(next.InstanceId) || shape || visual || metadata)
            {
                var domain = PartMapper.ToDomain(next);
                domain.isLoaded = true;
                if (_parts.TryGetValue(next.InstanceId, out var previous)) domain.DroneId = previous.DroneId;
                _parts[next.InstanceId] = domain;
            }
            if (pose) PartMapper.ApplyPose(next, view, _viewRegistry);
            if (articulation && view.TryGetComponent<CameraMountGeometry>(out var cameraMount))
            {
                cameraMount.ApplyAngles(next.CameraMountAngles);
                view.RefreshGeometryBounds();
            }
            if (shape && view.TryGetComponent<CustomizableBody>(out var body))
            {
                body.ApplyShape(next.HasBodyCustomization ? next.BodyCustomization.Clamped() : BodyCustomizationState.Default);
                body.CommitGeometry();
            }
            if (visual)
            {
                if (topology) view.ApplyVisualCommitted(next.VisualProperties);
                visuals.Add(next);
            }
            standoffs |= pose && (next.Type == PartType.TopPlate || next.Type == DroneAssemblyRules.RootPartType) &&
                (next.LifecycleState == PartLifecycleState.Installed || fresh ||
                 (old.Transform != null && next.Transform != null && !old.Transform.LocalScale.Equals(next.Transform.LocalScale)));
            geometry |= pose || shape || articulation;
        }
        if (standoffs)
            foreach (var next in target.Parts)
                if (next.Type == PartType.TopPlate) GetViewById(next.InstanceId).RefreshPlateStandoffs();

        bool wiring = !_electricalWires.SequenceEqual(target.Wires ?? new List<ElectricalWire>());
        _electricalWires.Clear();
        RestoreElectricalWires(target, _parts);
        // One final notification rebuilds routing and wires from the finished state.
        if (topology) RebuildDrones();
        else if (geometry || wiring) _eventBus.Publish(new AssemblyGeometryChangedEvent());
        if (wiring) _eventBus.Publish(new ElectricalWiringChangedEvent());
        if (!topology)
            foreach (var next in visuals)
                _eventBus.Publish(new PartVisualChangedEvent(next.InstanceId, next.VisualProperties));
    }

    private static bool SameMount(PartSaveData a, PartSaveData b) =>
        a.LifecycleState == b.LifecycleState && a.AttachedPartId == b.AttachedPartId &&
        a.AttachedSocketId == b.AttachedSocketId && a.AttachedZoneId == b.AttachedZoneId;

    private static bool SameTransform(TransformSaveData a, TransformSaveData b) =>
        a == null || b == null ? a == b :
        a.LocalPosition.Equals(b.LocalPosition) && a.LocalRotation.Equals(b.LocalRotation) &&
        a.HasLocalScale == b.HasLocalScale && a.LocalScale.Equals(b.LocalScale);

    private async Awaitable InternalLoad(
    AssemblySaveData saveData,
    bool clearBeforeLoad,
    bool postInitialize)
    {
        if (saveData == null)
            throw new ArgumentNullException(nameof(saveData));

        if (clearBeforeLoad)
        {
            ClearCurrentAssembly();
        }

        var domains = BuildDomain(saveData);

        var views = await CreateViews(domains);

        BindDomain(domains);

        ApplyState(saveData, views);
        RerootLegacyAssemblies(domains, views);
        RestoreElectricalWires(saveData, domains);
        foreach (var domain in domains.Values)
        {
            if (domain.Type == PartType.TopPlate)
                views[domain.InstanceId].RefreshPlateStandoffs();
        }

        if (postInitialize)
        {
            PostInitialize();
        }
        else _eventBus.Publish(new ElectricalWiringChangedEvent());
    }

    private AssemblySaveData CloneSave(
    AssemblySaveData source)
    {
        string json =
            JsonUtility.ToJson(source);

        return JsonUtility
            .FromJson<AssemblySaveData>(json);
    }


    private PartSaveData FindRootPart(
    AssemblySaveData saveData)
    {
        foreach (var part in saveData.Parts)
        {
            if (part.Type != DroneAssemblyRules.RootPartType)
                continue;

            if (_parts.TryGetValue(part.InstanceId, out var runtimePart)
                ? !string.IsNullOrEmpty(runtimePart.AttachedPartInstanceId)
                : !string.IsNullOrEmpty(part.AttachedPartId))
                continue;

            return part;
        }

        return saveData.Parts[0];
    }

    public void ClearCurrentAssembly()
    {
        foreach (var view in _viewRegistry.GetAllGOs())
        {
            view.SetActive(false);
            UnityEngine.Object.Destroy(view);
        }

        _viewRegistry.Clear();
        _mountingZonesByType.Clear();
        _parts.Clear();
        _electricalWires.Clear();
        RebuildDrones();
    }

    private Dictionary<string, PartDomainState> BuildDomain(AssemblySaveData saveData)
    {
        var result = new Dictionary<string, PartDomainState>();

        foreach (var partData in saveData.Parts)
        {
            var domain = PartMapper.ToDomain(partData);


            result.Add(domain.InstanceId, domain);
        }

        return result;
    }

    private async  Task<Dictionary<string, DronePartView>> CreateViews(
    Dictionary<string, PartDomainState> domains)
    {
        var result = new Dictionary<string, DronePartView>();

        foreach (var pair in domains)
        {
            var domain = pair.Value;

            var config = _configs.Get(domain.PartId);

            GameObject go = await _factory.CreateFromAddressables(config, Vector3.zero, Quaternion.identity);

            var view = go.GetComponent<DronePartView>();
            if (view == null)
            {
                view = go.AddComponent<DronePartView>();
                // This runtime component did not exist during prefab injection.
                _container.Inject(view);
            }

            // Factory already injects the prefab hierarchy.

            view.Init(domain.InstanceId, _eventBus, config.HasConstantMaterial);


            result.Add(domain.InstanceId, view);
            _viewRegistry.Register(domain.InstanceId, view.gameObject);
            domain.isLoaded = true;
        }

        return result;
    }

    private void BindDomain(Dictionary<string, PartDomainState> domains)
    {
        foreach (var pair in domains)
        {
            _parts.Add(pair.Key, pair.Value);
        }
    }

    private void ApplyState(
    AssemblySaveData saveData,
    Dictionary<string, DronePartView> views)
    {
        foreach (var partData in saveData.Parts)
        {
            var view = views[partData.InstanceId];




            PartMapper.ApplyToView(partData, view, _viewRegistry);
        }
    }

    private void PostInitialize()
    {
        RebuildDrones();

        // например:
        // - пересчёт физики
        // - перестройка связей
        // - уведомление UI

        //_eventBus.Publish(new AssemblyLoadedEvent
        //{
        //    Timestamp = DateTime.Now
        //});
    }

    private void RerootLegacyAssemblies(
        Dictionary<string, PartDomainState> domains,
        Dictionary<string, DronePartView> views)
    {
        foreach (var body in domains.Values)
        {
            if (body.Type != PartType.Body || !string.IsNullOrEmpty(body.AttachedPartInstanceId)) continue;
            // This migration describes the old Body -> Rays layout specifically.
            // Do not apply it to new root types with designer-authored mounting zones.
            var rays = domains.Values.FirstOrDefault(p => p.Type == PartType.Rays &&
                p.AttachedPartInstanceId == body.InstanceId);
            if (rays == null) continue;
            var raysView = views[rays.InstanceId];
            var bodyView = views[body.InstanceId];
            var socket = raysView.GetSocketByType(PartType.Body);
            if (socket == null) throw new InvalidOperationException("Rays prefab has no Body mount: " + rays.PartId);

            // Existing world poses and scales survive the graph reversal, including descendants.
            var bodyPosition = bodyView.transform.position;
            var bodyRotation = bodyView.transform.rotation;
            rays.Detach();
            raysView.Detach();
            body.AttachToPartSocket(rays.InstanceId, socket.SocketId);
            bodyView.AttachTo(socket.transform);
            bodyView.transform.SetPositionAndRotation(bodyPosition, bodyRotation);
            if (_dronesMetadata.TryGetValue(body.InstanceId, out var metadata))
            {
                metadata.DroneId = rays.InstanceId;
                _dronesMetadata[rays.InstanceId] = metadata;
            }
        }
    }

    


    #endregion


}
