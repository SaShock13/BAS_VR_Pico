using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Zenject;
using static UnityEngine.GraphicsBuffer;
using static UnityEngine.Rendering.STP;

public class Clean_AssemblyTest : MonoBehaviour
{
    [SerializeField] private ConfirmationView clearAssemblyConfirmation;
    [SerializeField] private PartPanelUI partPanel;
    [SerializeField] private Saver_TEST1 projectSaver;

    [SerializeField] private string[] partIds;


    [SerializeField] private Button[] buttons;




    private IEventBus _eventBus;
    public ISelectionService Selection;   
    private PartHighlightService _highlightService;
    private IGarageService _garage;
    [InjectOptional(Id = DroneTransferFlight.EngineClipId)] private AudioClip _transferEngineClip;
    private INotificationService _notifications;
    private DroneReadinessService _readinessService ;
    private IPartConfigRepository _configs;
    
    private IVisualPresetRepository _visualPresets;
    private IMaterialRegistry _materialDefs;
    private ValidateEffectsSystem _validateEffects;

    private Clean_AssemblySystem _assemblySystem;
    private ElectricalWireTool _wireTool;
    [Inject] private InspectorService _inspector;
    [Inject] private DroneValidationStateService _validationState;
    private PartViewRegistry _views;
    private DroneFocusEffect _focusEffect;
    private AddressablesPrefabService _prefabs;
    [SerializeField] private NearFarInteractor[] _interactors;

    [SerializeField] private NearFarInteractor _leftInteractor;
    [SerializeField] private NearFarInteractor _rightInteractor;

    private string _mainPartId = null;

    private bool inValidationMode = false;

    [Inject] IAppLogger _logger;

    [Inject]
    public void Construct(
        IEventBus eventBus,
        INotificationService notifications,
        ISelectionService selection,
        PartHighlightService highlightService,
        AddressablesPrefabService prefabs, 
        IGarageService garage,
        DroneReadinessService readinessService,
        IPartConfigRepository configs,
        IVisualPresetRepository visualPresets,
        IMaterialRegistry materialDefs,
        ValidateEffectsSystem validateEffects,
        DroneFocusEffect focusEffect,
        PartViewRegistry views,
        Clean_AssemblySystem assemblySystem,
        ElectricalWirePresentation wirePresentation
        )
    {

        _eventBus = eventBus;
        _notifications = notifications;
        Selection = selection;
        _eventBus.Subscribe<Clean_PartCreatedEvent>(OnPartCreated);
        _highlightService = highlightService;
        _prefabs = prefabs;
        _garage = garage;
        _readinessService = readinessService;
        _configs = configs;
        _visualPresets = visualPresets;
        _materialDefs = materialDefs;
        _validateEffects = validateEffects;
        _focusEffect = focusEffect;
        _views = views;
        _assemblySystem = assemblySystem;
        _wireTool = gameObject.AddComponent<ElectricalWireTool>();
        _wireTool.Configure(assemblySystem, views, eventBus, notifications, wirePresentation,
            _leftInteractor, _rightInteractor);
    }

    private void Awake()
    {
        //_interactors = FindObjectsByType<XRBaseInteractor>(FindObjectsSortMode.None);

        Debug.Log($"!!!!!!!!!!!!!!!!_interactors {_interactors.Length}");
        CreateTestPresets();


    }


   

    private void OnButtonClick(string id)
    {
        throw new NotImplementedException();
    }

    private void OnEnable()
    {
        foreach (XRBaseInteractor interactor in _interactors)
        {

            Debug.Log($"!!!!!!!!!!!!!interactor {interactor.name} Subscribed");
            interactor.selectEntered.AddListener(OnSelectEntered);
            interactor.selectExited.AddListener(OnSelectExited);
            interactor.hoverEntered.AddListener(OnHoverEnter);
            interactor.hoverExited.AddListener(OnHoverExit);
            
        }
        //triggerAction.action.performed += OnTriggerPressed;
        leftTriggerAction.action.performed += OnLeftTrigger;
        rightTriggerAction.action.performed += OnRightTrigger;



    }




    [SerializeField]
    private InputActionReference leftTriggerAction;
    [SerializeField]
    private InputActionReference rightTriggerAction;


    private void OnDisable()
    {
        foreach (var interactor in _interactors)
        {
            if (interactor == null) continue;
            interactor.selectEntered.RemoveListener(OnSelectEntered);
            interactor.selectExited.RemoveListener(OnSelectExited);
            interactor.hoverEntered.RemoveListener(OnHoverEnter);
            interactor.hoverExited.RemoveListener(OnHoverExit);
            _highlightService?.Exit(interactor);
        }
        leftTriggerAction.action.performed -= OnLeftTrigger;
        rightTriggerAction.action.performed -= OnRightTrigger;
    }




    private void CreateTestPresets()
    {
        _visualPresets.Save(new VisualPreset
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Racing Red",
            Visual = new PartVisualProperties
            {
                MaterialId = "carbon",
                Color = Color.red,
                Smoothness = 0.8f,
                Metallic = 0.2f
            }
        });

        _visualPresets.Save(new VisualPreset
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Military Green",
            Visual = new PartVisualProperties
            {
                MaterialId = "metal",
                Color = new Color(0.3f, 0.5f, 0.2f),
                Smoothness = 0.3f,
                Metallic = 0.8f
            }
        });

        _visualPresets.Save(new VisualPreset
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Chrome Black",
            Visual = new PartVisualProperties
            {
                MaterialId = "metal",
                Color = Color.black,
                Smoothness = 1f,
                Metallic = 1f
            }
        });

        Debug.Log("Test presets created");
    }

    private void OnHoverExit(HoverExitEventArgs arg0)
    {
        _highlightService.Exit(arg0.interactorObject);
    }


    private void OnLeftTrigger(InputAction.CallbackContext ctx)
    {
        if (_wireTool != null && _wireTool.TryHandleTrigger(_leftInteractor, ControllerHand.Left)) return;
        TrySelect(_leftInteractor, ControllerHand.Left);
    }
    

    private void OnRightTrigger(InputAction.CallbackContext ctx)
    {
        if (_wireTool != null && _wireTool.TryHandleTrigger(_rightInteractor, ControllerHand.Right)) return;
        TrySelect(_rightInteractor, ControllerHand.Right);
    }

    private void TrySelect(NearFarInteractor interactor, ControllerHand hand)
    {
        if (interactor == null || interactor.interactablesHovered.Count == 0)
            return;

        var hovered = interactor.interactablesHovered[0];

        var part =
            hovered.transform.GetComponentInParent<DronePartView>();

        if (part == null)
            return;

        Selection.Select(new SelectionTarget(
            SelectionType.Part,
            part.InstanceId));

        _eventBus.Publish(new PlaySFXRequest
        {
            SFXId = SFXId.PartSelected,
            Position = part.transform.position
        });
        _eventBus.Publish(new HapticFeedbackRequestedEvent
        {
            Hand = hand,
            Amplitude = 0.15f,
            Duration = 0.035f,
            Timestamp = DateTime.UtcNow
        });
    }


    private void OnHoverEnter(HoverEnterEventArgs arg0)
    {
        var hoveredTransform = arg0.interactableObject.transform;

        var view = hoveredTransform.GetComponent<DronePartView>();
        if (view == null)
        {
            Debug.LogWarning($"Hovered object does not have a DronePartView component: {hoveredTransform.name}");
            return;
        }

        _highlightService.Enter(view, arg0.interactorObject);
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {

        if(args.interactableObject.transform.TryGetComponent<DronePartView>( out var dronePartView))
        {
            Debug.Log($"OnSelectEntered {dronePartView.InstanceId!= null}");


            var domain = _assemblySystem.GetPartDomainState(dronePartView.InstanceId);

            var selectedDroneId = domain.DroneId;

            Selection.Select(
            new SelectionTarget(SelectionType.Part, dronePartView.InstanceId));

            //_selectionService.Select(dronePartView.InstanceId , selectedDroneId);
            // Detachment is handled by AssemblyGrabModeService through PartGrabStartedEvent.
        }
    }

   



    private void OnPartCreated(Clean_PartCreatedEvent @event)
    {

        //Debug.Log($"OnPartCreated event handled / Instance {@event.InstanceId}");

        //if (_mainPartId == null) _mainPartId = @event.InstanceId;  // самый первый деталь. Для теста
    }

    private void Update()
    {  

        if (Keyboard.current != null && Keyboard.current.yKey.wasPressedThisFrame)
        {
            StartCoroutine( CreateTestPartsCoroutine());   /// Костыль - друг за другом создавать Не получается из Addressables , Нужно либо с  паузами либо механизм ожидания окончания создания

            //string rndId = partIds[UnityEngine.Random.Range(0, partIds.Length)];

            //_eventBus.Publish(new Clean_CreatePartRequestEvent { PartId = rndId, Timestamp = DateTime.UtcNow });
        }

        if (Keyboard.current != null && Keyboard.current.iKey.wasPressedThisFrame)
            partPanel?.DeleteSelectedPart();
        if (Keyboard.current != null && Keyboard.current.uKey.wasPressedThisFrame)
            _eventBus.Publish(new LaunchFlightRequest());

        if (Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame)
        {
            PutSelectedDroneToGarage();
            

        }

        if (Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame)
            projectSaver?.SaveAndOpenGarage();

        if (Keyboard.current != null && Keyboard.current.f11Key.wasPressedThisFrame)
        {
            RequestClearAssembly();
        }

    }

    public void RequestClearAssembly()
    {
        clearAssemblyConfirmation?.Show("Удалить все детали из текущей сборки?", () =>
        {
            Selection.Clear();
            _assemblySystem.ClearCurrentAssembly();
            _notifications.Info("Сборка очищена");
        });
    }

    #region Validation Test

    public void ValidateDrone(string droneId)
    {
        if (!inValidationMode)
        {

            _views.TryGet(droneId, out var view);

            if (view != null)
            {
                _focusEffect.Initialize(view.transform);

                Debug.Log($"_validateEffectsSystem.Enter(); {this}");

                _validateEffects.Enter();
            }

            //_logger.Log($"*****Validate {droneId} ");
            DroneDomainState drone =
                _assemblySystem.GetDroneDomainState(droneId);

            _logger.Log($"********DroneDomain {drone != null} ");

            DroneRequirements requirements =
                CreateMissionRequirements();

            DroneValidationContext context =
                BuildContext(
                    drone,
                    requirements);

            DroneReadinessResult result =
                _readinessService.Validate(context);

            ShowValidationResult(result);
            inValidationMode = true;
        }else
        {
            _validateEffects.Exit();
            HideValidationResult();
            inValidationMode=false;
        }

    }

    private void HideValidationResult()
    {
        /// СКРЫТЬ UI ВАЛИДАЦИИ
    }

    /// <summary>
    /// Показать UI валидации
    /// </summary>
    /// <param name="result"></param>
    private void ShowValidationResult(DroneReadinessResult result)
    {

        foreach (var group in result.Groups)
        {
            Debug.Log(
                $"**********=== {group.GroupName} ===");

            foreach (var message in group.Messages)
            {
                Debug.Log(
                    $"***********{message.Severity}: {message.Message}");
            }
        }

        Debug.Log(
        $"******Готовность: {result.TotalScore:F0}%");

        if (result.IsReady) _logger.Log("*******Дрон готов к полету");
        else _logger.Log("******Дрон НЕ ГОТОВ к полету");
        
    }

    private DroneValidationContext BuildContext(DroneDomainState drone, DroneRequirements requirements)
    {
        List<PartDomainState> parts =
        drone.partInstanseIds
            .Select(id =>
                _assemblySystem.GetPartDomainState(id))
            .ToList();

        var rootView = _assemblySystem.GetViewById(drone.InstanceId);

        var partsByType = parts
            .GroupBy(x =>
                _configs.Get(x.PartId).PartType)
            .ToDictionary(
        g => g.Key,
        g => g.ToList());



        return new DroneValidationContext
        {
            Drone = drone,
            Parts = parts,
            Requirements = requirements,
            FullValidation = DroneValidationSettings.FullValidation,
            PartsByType = partsByType,
            droneTransform = rootView.transform
            
        };
    }

    private DroneRequirements CreateMissionRequirements()
    {
        return new DroneRequirements
        {
           

            MinFlightTimeMinutes = 4f,

            MinThrustToWeightRatio = 1.8f,

            MaxCenterOfMassOffset = 0.2f,

            CheckCollisions = true
        };
    }

    #endregion


    public void PutSelectedDroneToGarage()
    {
        // Resolve from the same current selection used by the drone panel.
        if (!_inspector.TryGetSelectedDrone(out var drone))
            return;

        if (!_validationState.IsValidated(drone.InstanceId))
        {
            _notifications.Warning("Валидация не пройдена. Нажмите «Пройти валидацию» в панели дрона.", 5f);
            return;
        }

        var droneView = _assemblySystem.GetViewById(drone.InstanceId);

        if (!_garage.HasFreeSlot())
        {

            Debug.Log($" Ангар заполнен. Удалите один из дронов. {this}");

            if (droneView != null)
                _notifications.ShowWorld("Ангар заполнен. Удалите один из дронов", droneView.transform, NotificationType.Warning);
            else
                _notifications.Info("Ангар заполнен. Удалите один из дронов");

            // SHOW WARNING TO USER           

        }
        else
        {
            
            var droneName = _assemblySystem.GetDroneName(drone.InstanceId);
            _garage.SaveDrone(drone.InstanceId);
            Selection.Clear();
            bool animated = DroneTransferFlight.Play(_assemblySystem, drone.InstanceId, _transferEngineClip);
            _assemblySystem.RemoveDrone(drone.InstanceId, animated);

            _notifications.Info($"Дрон {droneName} отправлен в ангар");
        }

        //string droneId =
        //    _selection.SelectedDroneId;

        //if (string.IsNullOrEmpty(droneId))
        //    return;

        //_garage.SaveDrone(droneId);

        //_assembly.RemoveDrone(droneId);
    }




    private IEnumerator CreateTestPartsCoroutine()
    {
        foreach (var id in partIds) 
        {
            _eventBus.Publish(new Clean_CreatePartRequestEvent { PartId = id, Timestamp = DateTime.UtcNow });
        }
        yield return new WaitForSeconds(0.5f);
        _assemblySystem.RebuildDrones();
    }
}

