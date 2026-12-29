#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CargoDeliveryVerification
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private sealed class RecordingBus : IEventBus
    {
        public IAppEvent Last;
        public void Initialize() { }
        public void Dispose() { }
        public void Publish<T>(T value) where T : IAppEvent => Last = value;
        public Task PublishAsync<T>(T value, CancellationToken cancellationToken = default) where T : IAppEvent { Publish(value); return Task.CompletedTask; }
        public int GetSubscriberCount<T>() where T : IAppEvent => 0;
        public IDisposable Subscribe<T>(Action<T> handler, EventPriority priority = EventPriority.Normal) where T : IAppEvent => throw new NotSupportedException();
        public IDisposable Subscribe<T>(Action<T> handler, Func<T, bool> filter, EventPriority priority = EventPriority.Normal) where T : IAppEvent => throw new NotSupportedException();
    }

    [MenuItem("Tools/BAS VR/Tests/Cargo Delivery")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var scene = SceneManager.GetSceneByPath(CargoDeliveryMissionSetup.ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(CargoDeliveryMissionSetup.ScenePath, OpenSceneMode.Additive);
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var environment = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FlightEnvironmentContext>(true)).Single();
            var catalog = AssetDatabase.LoadAssetAtPath<FlightEnvironmentCatalog>(FlightEnvironmentSetup.CatalogPath);
            var mission = AssetDatabase.LoadAssetAtPath<MissionDefinition>("Assets/_GAME/0_Scripts/MissionsSystem/Definitions/CargoMission.asset");
            Require(catalog.Find(catalog.FindMission(mission.MissionId).environmentId).scenePath == scene.path, "Catalog delivery scene.");
            Require(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == scene.path), "Delivery scene missing from build.");
            Require(mission.Steps.Count == 6 && mission.Steps[0] is CargoHandlingStepData &&
                mission.Steps[1] is PickUpCargoStepData && mission.Steps[5] is DeliverCargoStepData, "Mission step order.");
            Require(mission.Steps.OfType<FlyToPointStepData>().Count(s => s.RequireAttachedCargo) == 3, "Loaded passage steps.");
            foreach (var route in mission.Steps.OfType<FlyToPointStepData>())
                Require(environment.missionPoints.Count(p => p.Id == route.PointId) == 1, "Missing/duplicate route point.");

            var bus = new RecordingBus();
            var lesson = new CargoHandlingStep((CargoHandlingStepData)mission.Steps[0], bus);
            lesson.Enter();
            Require(!lesson.IsCompleted && bus.Last is MissionCompletionFeedbackEvent, "Instructions must wait for display.");
            for (int i = 0; i < ((CargoHandlingStepData)mission.Steps[0]).Pages.Length; i++)
            {
                Require(!lesson.IsCompleted, "Instructions finished before all pages.");
                ((MissionCompletionFeedbackEvent)bus.Last).OnDismissed();
            }
            Require(lesson.IsCompleted, "Instructions continuation.");
            var stoppedLesson = new CargoHandlingStep((CargoHandlingStepData)mission.Steps[0], bus);
            stoppedLesson.Enter();
            var pending = (MissionCompletionFeedbackEvent)bus.Last;
            stoppedLesson.Exit(); pending.OnDismissed();
            Require(!stoppedLesson.IsCompleted, "Stopped instructions continued.");

            var cargo = CloneCargo(environment.cargo, preview);
            var player = new GameObject("Verification drone"); SceneManager.MoveGameObjectToScene(player, preview);
            var target = new GameObject("Verification target"); SceneManager.MoveGameObjectToScene(target, preview);
            player.transform.position = target.transform.position = cargo.transform.position;
            var routeStep = new FlyToPointStep(target.transform, .85f, false, cargo);
            routeStep.Initialize(new MissionContext { Player = player.transform });
            routeStep.Enter(); routeStep.Tick();
            Require(!routeStep.IsCompleted, "Empty drone completed a loaded passage.");
            cargo.PickUp(); cargo.Release(); routeStep.Tick();
            Require(!routeStep.IsCompleted, "Dropped cargo completed passage.");
            cargo.PickUp(); routeStep.Tick();
            Require(routeStep.IsCompleted, "Attached cargo cannot pass checkpoint.");
            var earlyPickupLesson = new CargoHandlingStep((CargoHandlingStepData)mission.Steps[0], bus, cargo);
            earlyPickupLesson.Enter();
            var outdatedPage = (MissionCompletionFeedbackEvent)bus.Last;
            earlyPickupLesson.Tick();
            Require(earlyPickupLesson.IsCompleted, "Early pickup must skip remaining instruction pages.");
            earlyPickupLesson.Exit();
            var lastRequest = bus.Last;
            outdatedPage.OnDismissed();
            Require(ReferenceEquals(lastRequest, bus.Last), "Expired lesson queued another page after pickup.");

            int brokenEvents = 0;
            cargo.Broken += _ => brokenEvents++;
            cargo.ApplyImpact(.55f); Require(!cargo.IsBroken, "Threshold equality broke cargo.");
            cargo.ApplyImpact(.56f); cargo.ApplyImpact(10f);
            Require(cargo.IsBroken && !cargo.IsAttached && !cargo.CanAttach && !cargo.CanRemainAttached && brokenEvents == 1, "Broken cargo invariant/event count.");
            Require(!cargo.GetComponent<Renderer>().enabled && cargo.transform.Find("Broken Cargo").gameObject.activeSelf, "Broken visual.");
            cargo.Deliver(); Require(!cargo.IsDelivered, "Broken cargo delivered.");

            var deliveryCargo = CloneCargo(environment.cargo, preview);
            target.transform.position = new Vector3(0, .5f, 0);
            var delivery = new DeliverCargoStep(deliveryCargo, target.transform);
            deliveryCargo.transform.position = target.transform.position + Vector3.up;
            deliveryCargo.PickUp(); deliveryCargo.Release();
            Set(deliveryCargo, "_lastSupportTime", Time.time);
            deliveryCargo.transform.position = target.transform.position + Vector3.up * .1f;
            Set(delivery, "_settledTime", .6f); delivery.Tick();
            Require(!deliveryCargo.IsDelivered, "High release counted as delivery.");
            deliveryCargo.transform.position = target.transform.position + Vector3.up * .3f;
            deliveryCargo.PickUp(); deliveryCargo.Release();
            deliveryCargo.transform.position = target.transform.position + Vector3.up * .1f;
            Set(deliveryCargo, "_lastSupportTime", float.NegativeInfinity);
            Set(delivery, "_settledTime", .6f); delivery.Tick();
            Require(!deliveryCargo.IsDelivered, "Unsupported cargo delivered.");
            Set(deliveryCargo, "_lastSupportTime", Time.time);
            Set(delivery, "_settledTime", .6f); delivery.Tick();
            Require(deliveryCargo.IsDelivered, "Gentle supported release did not deliver after settling.");

            var runtime = new MissionRuntime(new System.Collections.Generic.List<MissionStep>(),
                new System.Collections.Generic.List<MissionCondition>(), mission);
            runtime.Start(new MissionContext()); runtime.FailFlight("Груз разрушен сильным ударом");
            Require(runtime.State == MissionState.Failed, "Standard mission failure state.");
            runtime.Stop();
            Debug.Log("PASS Cargo Delivery: scene/catalog/build, six steps, instruction continuation/cancellation, loaded passages, impact boundary/one-shot break/visual, broken delivery rejection, high release rejection, support requirement, gentle delivery and failure state. PhysX collision callbacks and XR controls still require Play Mode/device validation.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static Cargo CloneCargo(Cargo source, Scene scene)
    {
        var clone = UnityEngine.Object.Instantiate(source.gameObject);
        SceneManager.MoveGameObjectToScene(clone, scene);
        var cargo = clone.GetComponent<Cargo>();
        typeof(Cargo).GetMethod("Awake", Private).Invoke(cargo, null);
        return cargo;
    }
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
#endif
