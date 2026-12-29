#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using NUnit.Framework;

public static class TutorialPresentationVerification
{
    [MenuItem("Tools/BAS VR/Verify/Tutorial panel stop and placement")]
    public static void Verify() => Debug.Log(Run());

    public static string Run()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var scene = EditorSceneManager.NewPreviewScene();
        var bus = (IEventBus)Activator.CreateInstance(typeof(MissionHintRegressionChecks).GetNestedType("Bus", BindingFlags.NonPublic), true);
        TutorialMissionPanel view = null;
        TutorialNavigationService navigation = null;
        Mesh mesh = null;
        var definitions = new List<ScriptableObject>();
        try
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab"), scene);
            view = go.GetComponent<TutorialMissionPanel>();
            var cameraGo = new GameObject("Tutorial Test Viewer", typeof(Camera));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraGo, scene);
            var so = new SerializedObject(view);
            so.FindProperty("viewer").objectReferenceValue = cameraGo.GetComponent<Camera>();
            so.ApplyModifiedPropertiesWithoutUndo();
            view.Construct(bus);
            typeof(TutorialMissionPanel).GetMethod("OnEnable", hidden).Invoke(view, null);
            var catalog = (TutorialCatalog)so.FindProperty("catalog").objectReferenceValue;
            var panel = (RectTransform)so.FindProperty("panel").objectReferenceValue;
            var movable = panel.GetComponent<MovablePanelView>();
            var grab = panel.GetComponent<XRGrabInteractable>();
            Assert.IsNotNull(movable);
            Assert.IsFalse(grab.throwOnDetach);
            Assert.IsFalse(grab.trackScale);
            Assert.AreEqual(8, grab.colliders.Count);
            Assert.IsTrue(grab.colliders.All(c => c.name.StartsWith("Grip collider ") && !c.isTrigger));
            Assert.IsTrue(panel.GetComponent<Rigidbody>().isKinematic);
            Assert.IsFalse(panel.GetComponent<Rigidbody>().useGravity);
            var actions = (RectTransform)so.FindProperty("completionActions").objectReferenceValue;
            var body = (TMP_Text)so.FindProperty("body").objectReferenceValue;
            var finish = panel.Find("CompletionActions/Finish").GetComponent<Button>();
            var repeat = panel.Find("CompletionActions/Repeat").gameObject;
            Assert.AreEqual(0, finish.onClick.GetPersistentEventCount(), "Click must not finish training.");
            var hold = finish.GetComponent<TutorialFinishHoldButton>();
            var next = panel.Find("CompletionActions/Next").GetComponent<Button>();
            next.onClick.SetPersistentListenerState(0, UnityEventCallState.EditorAndRuntime);
            var heldTime = typeof(TutorialFinishHoldButton).GetMethod("AdvanceHold", hidden);
            var pointer = new PointerEventData(null) { pointerId = 41, button = PointerEventData.InputButton.Left };
            var controllerGo = new GameObject("Tutorial Controller", typeof(MissionController), typeof(SceneMissionBinder));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(controllerGo, scene);
            var controller = controllerGo.GetComponent<MissionController>();
            var flight = new FlightTutorialService(bus);
            typeof(FlightTutorialService).GetField("_controller", hidden).SetValue(flight, controller);
            navigation = new TutorialNavigationService(bus, catalog, null, scene, null, flight);
            navigation.ConfigureAssembly(controller, controllerGo.GetComponent<SceneMissionBinder>());
            navigation.Initialize();
            int stops = 0;
            using var subscription = bus.Subscribe<StopTutorialRequest>(_ => stops++);
            foreach (var kind in new[] { TutorialKind.Assembly, TutorialKind.Customization, TutorialKind.Flight })
            {
                var mission = catalog.Get(kind);
                var definition = ScriptableObject.CreateInstance<MissionDefinition>(); definitions.Add(definition);
                definition.MissionName = mission.MissionName;
                var data = ScriptableObject.CreateInstance<WaitStepData>(); definitions.Add(data);
                definition.Steps = new List<MissionStepData> { data };
                for (int i = 0; i < mission.Steps.Count; i++)
                {
                    controller.StartMission(new MissionRuntime(new List<MissionStep> { new WaitStep(999) }, new List<MissionCondition>(), definition, bus));
                    var step = mission.Steps[i];
                    string text = step switch { AssemblyTutorialStepData a => a.Description, CustomizationTutorialStepData c => c.Description, FlightTutorialStepData f => f.Description, _ => "" };
                    MissionEvents.ObjectiveChanged?.Invoke(new MissionObjectiveInfo(mission.MissionName, "", step.WithControllerNames(text), i, mission.Steps.Count));
                    Assert.IsTrue(actions.gameObject.activeSelf && finish.gameObject.activeInHierarchy);
                    Assert.IsFalse(repeat.activeSelf);
                    Assert.IsTrue(next.gameObject.activeSelf);
                    Assert.IsTrue(panel.GetComponent<CanvasGroup>().blocksRaycasts);
                    Assert.IsTrue(body.preferredHeight <= body.rectTransform.rect.height + .1f);
                    Assert.IsTrue(128 + body.rectTransform.rect.height + 18 + actions.rect.height <= panel.rect.height);
                    Assert.AreEqual(new Vector2(1200, 600), panel.sizeDelta);
                    int before = stops;
                    finish.onClick.Invoke(); finish.onClick.Invoke();
                    Assert.AreEqual(before, stops, "Short clicks finished training.");
                    hold.OnPointerDown(pointer);
                    heldTime.Invoke(hold, new object[] { 1.49f });
                    Assert.AreEqual(before, stops, "Finished before 1.5 seconds.");
                    hold.OnPointerExit(new PointerEventData(null) { pointerId = 42 });
                    Assert.Greater(finish.GetComponentInChildren<TutorialHoldProgress>().Progress, .9f);
                    hold.OnPointerUp(pointer);
                    Assert.AreEqual(0f, finish.GetComponentInChildren<TutorialHoldProgress>().Progress);
                    heldTime.Invoke(hold, new object[] { 2f });
                    Assert.AreEqual(before, stops, "Released hold still finished training.");
                    hold.OnPointerDown(pointer);
                    heldTime.Invoke(hold, new object[] { .75f });
                    hold.OnPointerExit(pointer);
                    heldTime.Invoke(hold, new object[] { 2f });
                    Assert.AreEqual(before, stops, "Leaving the button failed to cancel holding.");
                    Assert.AreEqual(0f, finish.GetComponentInChildren<TutorialHoldProgress>().Progress);
                    hold.OnPointerDown(pointer);
                    heldTime.Invoke(hold, new object[] { 1.51f });
                    heldTime.Invoke(hold, new object[] { 2f });
                    Assert.AreEqual(before + 1, stops);
                    Assert.AreEqual(MissionState.Inactive, controller.State);
                    Assert.IsFalse(panel.gameObject.activeSelf);
                }
            }
            foreach (var kind in new[] { TutorialKind.Assembly, TutorialKind.Customization, TutorialKind.Flight })
            {
                var mission = catalog.Get(kind);
                var tracked = Enumerable.Range(0, mission.Steps.Count).Select(_ => new TrackingStep()).ToList();
                var runtime = new MissionRuntime(tracked.Cast<MissionStep>().ToList(), new List<MissionCondition>(), mission, bus);
                if (kind == TutorialKind.Flight)
                    typeof(FlightTutorialService).GetField("_definition", hidden).SetValue(flight, mission);
                controller.StartMission(runtime);
                Assert.AreEqual(1, tracked[0].Enters);
                runtime.SkipTutorialStep(mission, 1);
                Assert.AreEqual(0, tracked[0].Exits, "Stale step request accepted.");
                runtime.SkipTutorialStep(catalog.Get(kind == TutorialKind.Assembly ? TutorialKind.Customization : TutorialKind.Assembly), 0);
                Assert.AreEqual(0, tracked[0].Exits, "Another tutorial request accepted.");
                runtime.Pause();
                view.NextStep();
                Assert.AreEqual(0, tracked[0].Exits, "Paused tutorial skipped.");
                runtime.Resume();
                for (int i = 0; i < tracked.Count; i++)
                {
                    next.onClick.Invoke();
                    Assert.AreEqual(1, tracked[i].Exits, "Skip must exit the current step exactly once.");
                    if (i + 1 < tracked.Count) Assert.AreEqual(1, tracked[i + 1].Enters);
                }
                Assert.AreEqual(MissionState.Completed, runtime.State);
                Assert.IsFalse(next.gameObject.activeSelf);
                view.NextStep();
                Assert.AreEqual(1, tracked.Last().Exits);
            }
            var anchorGo = new GameObject("Drone Surface", typeof(MeshFilter));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(anchorGo, scene);
            mesh = new Mesh();
            mesh.vertices = new[] { new Vector3(-.8f,-.4f,0), new Vector3(.8f,.4f,0), new Vector3(-.8f,.4f,0) };
            mesh.RecalculateBounds();
            anchorGo.GetComponent<MeshFilter>().sharedMesh = mesh;
            anchorGo.transform.SetPositionAndRotation(new Vector3(3, 1.5f, 4), Quaternion.Euler(0, 40, 0));
            so.FindProperty("assemblyDroneSurface").objectReferenceValue = anchorGo.GetComponent<MeshFilter>();
            so.ApplyModifiedPropertiesWithoutUndo();
            var assembly = catalog.Assembly;
            MissionEvents.MissionStarted?.Invoke(assembly.MissionName);
            MissionEvents.ObjectiveChanged?.Invoke(new MissionObjectiveInfo(assembly.MissionName, "", "First", 0, assembly.Steps.Count));
            var local = anchorGo.transform.InverseTransformPoint(panel.position);
            Assert.Less(local.x + panel.rect.width * panel.lossyScale.x * .5f, mesh.bounds.min.x);
            var moved = panel.position + new Vector3(.4f, .2f, -.3f);
            var rotation = Quaternion.Euler(10, 70, 0);
            panel.SetPositionAndRotation(moved, rotation);
            MissionEvents.ObjectiveChanged?.Invoke(new MissionObjectiveInfo(assembly.MissionName, "", "Second", 1, assembly.Steps.Count));
            Assert.Less(Vector3.Distance(moved, panel.position), .0001f);
            Assert.Less(Quaternion.Angle(rotation, panel.rotation), .001f);
            movable.ResetPosition();
            Assert.Greater(Vector3.Distance(moved, panel.position), .1f);
            return "PASS: next-step routes all three tutorials and exits each step once; stale/wrong/paused requests rejected; finish requires 1.5 seconds and cancels on release; text/actions fit; panel placement and reset preserved.";
        }
        finally
        {
            navigation?.Dispose();
            if (view != null) typeof(TutorialMissionPanel).GetMethod("OnDisable", hidden).Invoke(view, null);
            EditorSceneManager.ClosePreviewScene(scene);
            if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
            foreach (var asset in definitions) if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
            bus.Dispose();
        }
    }

    private sealed class TrackingStep : MissionStep
    {
        public int Enters, Exits;
        public override string Description => "Test step";
        public override void Enter() => Enters++;
        public override void Exit() => Exits++;
    }
}
#endif

