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
            finish.onClick.SetPersistentListenerState(0, UnityEventCallState.EditorAndRuntime);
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
                    Assert.IsTrue(panel.GetComponent<CanvasGroup>().blocksRaycasts);
                    Assert.IsTrue(body.preferredHeight <= body.rectTransform.rect.height + .1f);
                    Assert.IsTrue(128 + body.rectTransform.rect.height + 18 + actions.rect.height <= panel.rect.height);
                    Assert.AreEqual(new Vector2(1200, 600), panel.sizeDelta);
                    int before = stops;
                    finish.onClick.Invoke(); finish.onClick.Invoke();
                    Assert.AreEqual(before + 1, stops);
                    Assert.AreEqual(MissionState.Inactive, controller.State);
                    Assert.IsFalse(panel.gameObject.activeSelf);
                }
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
            return "PASS: Finish stops the actual runtime exactly once on all 36 steps; text/actions fit; only grip is grabbable; assembly panel appears left of drone panel; moved pose persists across steps; reset restores home.";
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
}
#endif

