using UnityEngine;
using Zenject;

public class EventBusInstaller : MonoInstaller
{
    [SerializeField] private bool installMenuNavigation;
    [SerializeField] private AssemblyEnvironmentCatalog assemblyEnvironmentCatalog;
    [SerializeField] private bool installFlightMenu;
    [SerializeField] private SFXLibrary sfxLibrary;
    [SerializeField] private bool installPhotoStudio;
    [SerializeField] private TutorialCatalog tutorialCatalog;

    public override void InstallBindings()
    {
        Container.Bind<IEventBus>()
            .To<EventBus>()
            .AsSingle()
            .NonLazy();

        Container.BindInitializableExecutionOrder<IEventBus>(-100); 
        Container.BindInterfacesTo<LocalizationService>().AsSingle();
        Container.Bind<INotificationService>().To<NotificationService>().AsSingle();
        if (tutorialCatalog != null)
        {
            Container.BindInstance(tutorialCatalog);
            Container.BindInterfacesAndSelfTo<TutorialNavigationService>().AsSingle().WithArguments(gameObject.scene);
        }
        Container.BindInterfacesAndSelfTo<HandTrackingWarning>().AsSingle();
        Container.BindInterfacesTo<QuitGameService>().AsSingle();
        Container.BindInterfacesTo<RenderDistanceSettings>().AsSingle().WithArguments(gameObject.scene);
        Container.BindInterfacesTo<ComfortSettings>().AsSingle().WithArguments(gameObject.scene);
        Container.BindInterfacesTo<DroneCameraSettings>().AsSingle();
        Container.BindInterfacesTo<HapticFeedbackService>().AsSingle();
        Container.BindInterfacesTo<MenuHapticFeedback>().AsSingle().WithArguments(gameObject.scene);
        if (installPhotoStudio)
        {
            Container.Bind<PhotoStudioView>().FromComponentInHierarchy().AsSingle();
            Container.BindInterfacesTo<PhotoStudioService>().AsSingle();
        }
        if (sfxLibrary != null)
        {
            Container.BindInstance(sfxLibrary);
            Container.BindInterfacesTo<SFXPlayer>().AsSingle();
            Container.BindInterfacesTo<SFXService>().AsSingle();
        }
        if (installFlightMenu)
        {
            Container.BindInterfacesTo<FlightMenuService>().AsSingle();
            Container.BindInterfacesAndSelfTo<FlightTutorialService>().AsSingle();
        }
        if (installMenuNavigation)
        {
            if (assemblyEnvironmentCatalog != null) Container.BindInstance(assemblyEnvironmentCatalog);
            Container.BindInterfacesTo<SceneLoader>().AsSingle();
            Container.Bind<LoadingSceneTransition>().AsSingle();
            Container.BindInterfacesTo<MenuNavigationService>().AsSingle();
            Container.BindInterfacesTo<AssemblyProjectMenuService>().AsSingle();
        }
        Debug.Log("[EventBusInstaller] EventBus installed");
    }
}
