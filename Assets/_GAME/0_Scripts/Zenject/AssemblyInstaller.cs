using System.Collections.Generic;
using UnityEngine;
using Zenject;

public class AssemblyInstaller : MonoInstaller
{
    [SerializeField] private FlightEnvironmentCatalog flightEnvironmentCatalog;
    [UnityEngine.Serialization.FormerlySerializedAs("skipAssemblySaveBeforeFlight")]
    [SerializeField] private bool launchStoredDrones;
    [SerializeField] private List<PartConfig> partConfigs;
    [SerializeField] private PartHoverInfoView partHoverInfoPrefab;
    [SerializeField] private Transform partInfoViewer;

    [SerializeField] private PartSpawnAnimator spawnAnimator;
    [SerializeField] private VFXLibrary vfxLibrary;
    [SerializeField] private AudioClip droneTransferEngineClip;

    public override void InstallBindings()
    {
        if (flightEnvironmentCatalog != null)
            Container.BindInstance(flightEnvironmentCatalog).AsSingle();
        Container.BindInstance(vfxLibrary);
        Container.BindInterfacesTo<VFXPlayer>().AsSingle();
        Container.BindInterfacesTo<VFXService>().AsSingle();
        Container.Bind<IPartConfigRepository>().To<PartConfigRepository>().AsSingle().WithArguments(partConfigs);
        Container.Bind<IPartFactory>().To<PartFactory>().AsSingle();
        Container.Bind<ISocketResolver>().To<SocketRegistry>().AsSingle();

        Container.BindInterfacesAndSelfTo<JsonSaveService>().AsSingle();
        Container.Bind<IGarageService>().To<GarageService>().AsSingle();
        Container.Bind<IGarageSaveService>().To<JsonGarageSaveService>().AsSingle();
        if (droneTransferEngineClip != null)
            Container.Bind<AudioClip>().WithId(DroneTransferFlight.EngineClipId).FromInstance(droneTransferEngineClip);

        Container.BindInterfacesAndSelfTo<PartViewRegistry>().AsSingle();
        Container.Bind<ISelectionService>().To<SelectionService>().AsSingle();

        Container.BindInterfacesAndSelfTo<Clean_AssemblySystem>().AsSingle();
        Container.BindInterfacesAndSelfTo<ElectricalWirePresentation>().AsSingle().WithArguments(gameObject.scene);
        DroneValidationInstaller.InstallValidationBindings(Container);
        Container.BindInterfacesTo<FlightLaunchService>().AsSingle()
            .WithArguments(launchStoredDrones);
        Container.BindInterfacesTo<PhotoSessionService>().AsSingle().WithArguments(launchStoredDrones);
        Container.BindInterfacesAndSelfTo<AssemblyGrabModeService>().AsSingle();
        Container.BindInterfacesAndSelfTo<PartHighlightService>().AsSingle();
        if (partHoverInfoPrefab != null && partInfoViewer != null)
            Container.BindInterfacesTo<PartHoverInfoPresenter>().AsSingle()
                .WithArguments(partHoverInfoPrefab, partInfoViewer, gameObject.scene);

        Container.BindInterfacesAndSelfTo<PartTransformAdjustmentService>().AsSingle();
        Container.BindInterfacesAndSelfTo<ArmCoverScaleService>().AsSingle();
        Container.BindInterfacesAndSelfTo<BodyCustomizationService>().AsSingle();
        Container.BindInterfacesAndSelfTo<CameraMountAdjustmentService>().AsSingle();

        Container.BindInterfacesAndSelfTo<UserActivityService>().AsSingle();

        // Selection Install
        Container.BindInterfacesAndSelfTo<InspectorService>().AsSingle();
        Container.BindInterfacesAndSelfTo<DronePhysicsStatsBuilder>().AsSingle();
        Container.BindInterfacesAndSelfTo<FlightWinchService>().AsSingle();




        Container
        .Bind<PartSpawnAnimator>()
        .FromInstance(spawnAnimator)
        .AsSingle();


    }
}
