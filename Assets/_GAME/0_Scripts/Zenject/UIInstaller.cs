using UnityEngine;
using Zenject;

public class UIInstaller : MonoInstaller
{
    [SerializeField]
    private HintScenarioDefinition _hintScenarioDefinition;


    public override void InstallBindings()
    {
        Container.Bind<ITabletService>().To<TabletService>().AsSingle();
        Container.BindInterfacesTo<MissionFeedbackService>().AsSingle();
        Container.Bind<IHintService>().To<HintService>().AsSingle();
        Container.BindInterfacesTo<ControllerButtonHintService>().AsSingle();
        Container.BindInterfacesAndSelfTo<MenuButtonHintService>().AsSingle();

        Container.BindInterfacesTo<HintScenarioController>()
        .AsSingle();

        Container.BindInstance(_hintScenarioDefinition)
            .AsSingle();
    }
}
