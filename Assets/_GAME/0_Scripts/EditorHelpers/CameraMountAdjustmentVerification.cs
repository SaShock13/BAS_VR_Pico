#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Zenject;

public static class CameraMountAdjustmentVerification
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    [MenuItem("Tools/BAS VR/Verify GoPro Mount Adjustment")]
    public static async void Run() => await RunAsync();

    public static async Task RunAsync()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Edit Mode verification only.");
        GoProPartsSetup.Validate();
        VerifyAuthoredUI();
        var scene = EditorSceneManager.NewPreviewScene();
        using var bus = new EventBus(new Logger(), new DiContainer()); bus.Initialize();
        CameraMountAdjustmentService service = null;
        InspectorService inspector = null;
        Clean_AssemblySystem assembly = null;
        try
        {
            var mountConfig = Config("GoPro_Mount"); var cameraConfig = Config("GoPro_Camera");
            var bodyConfig = AssetDatabase.LoadAssetAtPath<GameObject>(NewPartsMigration.Root + "/Bodies/D6Body.prefab")
                .GetComponent<PartViewConfigLink>().Config;
            var repository = new PartConfigRepository(new[] { bodyConfig, mountConfig, cameraConfig });
            var registry = new PartViewRegistry(bus); var selection = new SelectionService();
            assembly = new Clean_AssemblySystem(bus, new Logger(), repository, null, registry, new DiContainer(), null, selection, null, null);
            typeof(Clean_AssemblySystem).GetField("_userActivity", Hidden).SetValue(assembly, new Activity()); assembly.Initialize();
            var states = (Dictionary<string, PartDomainState>)typeof(Clean_AssemblySystem).GetField("_parts", Hidden).GetValue(assembly);
            var body = ArmCoverPrototypeVerification.Create(bodyConfig, "body", scene, bus, assembly, registry, states);
            var mount = ArmCoverPrototypeVerification.Create(mountConfig, "mount", scene, bus, assembly, registry, states);
            var camera = ArmCoverPrototypeVerification.Create(cameraConfig, "camera", scene, bus, assembly, registry, states);
            foreach (var state in states.Values) state.isLoaded = true;
            body.transform.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(12, 35, -8));
            Attach(bus, "mount", "body", GoProPartsSetup.BodySocketId);
            Attach(bus, "camera", "mount", GoProPartsSetup.CameraSocketId);
            var geometry = mount.GetComponent<CameraMountGeometry>();
            var pivot = geometry.UpperPivot;
            var socket = mount.GetSocket(GoProPartsSetup.CameraSocketId);
            var lower = mount.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "GoPro_Mount_Lower");
            var upper = mount.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "GoPro_Mount_Upper");
            Require(upper.transform.IsChildOf(pivot) && !lower.transform.IsChildOf(pivot) && socket.transform.IsChildOf(pivot),
                "Moving mesh/socket or fixed lower mesh hierarchy is incorrect.");
            Require(Vector3.Distance(pivot.localPosition, new Vector3(0, .035f, 0)) < 1e-6f, "Hinge pivot is not centered at 35mm.");
            var fixedPosition = lower.transform.position; var fixedRotation = lower.transform.rotation;
            var pivotPosition = pivot.position; var initialCameraPosition = camera.transform.position;
            service = new CameraMountAdjustmentService(assembly, registry, bus); service.Initialize();
            Require(service.TryOpen("mount", out var session), "Mount editing session unavailable.");
            Require(!service.TryOpen("camera", out _) && !service.TryOpen("body", out _), "Wrong part type is editable.");
            int snapshots = 0, geometryChanges = 0;
            using var snapshot = bus.Subscribe<AssemblyChangedEvent>(_ => snapshots++);
            using var changed = bus.Subscribe<AssemblyGeometryChangedEvent>(_ => geometryChanges++);
            for (int i = 1; i <= 20; i++) Require(service.Preview(session, new Vector2(i * 2f, i)), "Continuous preview rejected.");
            Require(snapshots == 0 && geometryChanges == 0, "Drag preview published global events.");
            Require(lower.transform.position == fixedPosition && Quaternion.Angle(lower.transform.rotation, fixedRotation) < .001f &&
                Vector3.Distance(pivot.position, pivotPosition) < 1e-6f, "Fixed base or hinge pivot moved.");
            Require(Vector3.Distance(camera.transform.position, initialCameraPosition) > .005f && camera.transform.parent == socket.transform,
                "Installed camera did not follow the upper socket.");
            Require(Vector3.Distance(camera.transform.position, socket.AttachPoint.position) < 1e-6f &&
                Quaternion.Angle(camera.transform.rotation, socket.AttachPoint.rotation) < .001f, "Camera separated from its socket.");
            bus.Publish(new CommitCameraMountAdjustmentRequest { InstanceId = "mount" });
            Require(snapshots == 1 && geometryChanges == 1, "Drag did not commit exactly once.");
            bus.Publish(new CommitCameraMountAdjustmentRequest { InstanceId = "mount" });
            Require(snapshots == 1, "Repeated release created another undo step.");
            Require(!service.Preview(session, new Vector2(float.NaN, 0)) && !service.Preview(session, new Vector2(0, float.PositiveInfinity)),
                "Non-finite angles accepted.");
            bus.Publish(new SetCameraMountAnglesRequest { InstanceId = "mount", Angles = new Vector2(405, 90) });
            Require(states["mount"].CameraMountAngles == new Vector2(45, 60), "Yaw normalization or tilt clamp failed.");
            var save = JsonUtility.FromJson<PartSaveData>(JsonUtility.ToJson(PartMapper.ToSaveData(states["mount"], mount.transform)));
            Require(PartMapper.ToDomain(save).CameraMountAngles == new Vector2(45, 60), "Angles did not round-trip through JSON.");
            geometry.ApplyAngles(Vector2.zero); PartMapper.ApplyToView(save, mount, registry);
            Require(Quaternion.Angle(pivot.localRotation, CameraMountRotation.Rotation(new Vector2(45, 60))) < .001f,
                "JSON view restore did not restore the moving upper mesh.");
            var legacy = JsonUtility.FromJson<PartSaveData>("{\"Type\":" + (int)PartType.CameraMount + "}");
            Require(PartMapper.ToDomain(legacy).CameraMountAngles == Vector2.zero, "Old saves do not default to neutral angles.");
            await VerifyBodyScaling(body, mount, camera, assembly, registry, states, bus);
            bus.Publish(new SetCameraMountAnglesRequest { InstanceId = "mount", Angles = Vector2.zero });
            var history = (UndoRedoService)typeof(Clean_AssemblySystem).GetField("_undoRedo", Hidden).GetValue(assembly);
            history.Initialize();
            bus.Publish(new SetCameraMountAnglesRequest { InstanceId = "mount", Angles = new Vector2(30, -25) });
            assembly.Undo(); await WaitForHistory(history);
            Require(states["mount"].CameraMountAngles == Vector2.zero && Quaternion.Angle(pivot.localRotation, Quaternion.identity) < .001f,
                "Undo did not restore neutral mount articulation.");
            assembly.Redo(); await WaitForHistory(history);
            Require(states["mount"].CameraMountAngles == new Vector2(30, -25) &&
                Quaternion.Angle(pivot.localRotation, CameraMountRotation.Rotation(new Vector2(30, -25))) < .001f,
                "Redo did not restore mount articulation.");
            Require(!service.Preview(session, new Vector2(10, 10)), "Stale pre-undo session was accepted.");
            inspector = new InspectorService(selection, assembly, bus, repository);
            VerifyHandles(scene, mount, service, bus, inspector, selection);
            service.Dispose(); service = null;
            Require(bus.GetSubscriberCount<SetCameraMountAnglesRequest>() == 0 &&
                bus.GetSubscriberCount<CommitCameraMountAdjustmentRequest>() == 0, "Adjustment service leaked subscriptions.");
        }
        finally
        {
            inspector?.Dispose(); service?.Dispose(); assembly?.Dispose();
            EditorSceneManager.ClosePreviewScene(scene);
        }
        Debug.Log("PASS GoPro: fixed base, hinge pivot, installed camera/socket motion, limits, JSON/legacy restore, actual undo/redo, buttons, both XR arc drags, one release commit, deselection cleanup, FBX links and 7000 triangles. No Play Mode entered.");
    }

    private static async Task VerifyBodyScaling(DronePartView body, DronePartView mount, DronePartView camera,
        Clean_AssemblySystem assembly, PartViewRegistry registry, Dictionary<string, PartDomainState> states, IEventBus bus)
    {
        using var bodies = new BodyCustomizationService(assembly, registry, bus); bodies.Initialize();
        Require(bodies.TryOpen("body", out var edit), "Body scaling session missing.");
        var mountScale = mount.transform.lossyScale; var cameraScale = camera.transform.lossyScale;
        var socket = body.GetSocket(GoProPartsSetup.BodySocketId);
        var anchor = socket.transform.parent.localPosition;
        void Check()
        {
            Require(Vector3.Distance(mount.transform.lossyScale, mountScale) < .00001f &&
                Vector3.Distance(camera.transform.lossyScale, cameraScale) < .00001f,
                $"Body scaling resized the mount/camera: body={body.transform.localScale:F6}, mount={mount.transform.lossyScale:F6} expected={mountScale:F6}, camera={camera.transform.lossyScale:F6} expected={cameraScale:F6}, compensation={socket.transform.parent.localScale:F6}.");
            foreach (var t in new[] { mount.transform, camera.transform })
            {
                var matrix = t.localToWorldMatrix;
                var x = matrix.MultiplyVector(Vector3.right).normalized;
                var y = matrix.MultiplyVector(Vector3.up).normalized;
                var z = matrix.MultiplyVector(Vector3.forward).normalized;
                Require(Mathf.Abs(Vector3.Dot(x, y)) < .00001f && Mathf.Abs(Vector3.Dot(x, z)) < .00001f &&
                    Mathf.Abs(Vector3.Dot(y, z)) < .00001f, "Non-uniform body scale sheared the camera/mount.");
            }
            Require(Vector3.Distance(socket.transform.position, body.transform.TransformPoint(anchor)) < .00001f,
                "Scale compensation displaced the body socket anchor.");
            Require(Vector3.Distance(camera.transform.position, mount.GetSocket(GoProPartsSetup.CameraSocketId).AttachPoint.position) < .00001f,
                "Camera separated from its upper socket while scaling the body.");
        }
        foreach (var scale in new[] { Vector3.one * 2f, Vector3.one * .4f, new Vector3(2f, .6f, 1.5f) })
        {
            var requested = edit.Current; requested.Scale = scale;
            Require(bodies.Preview(edit, requested), "Body scale preview rejected."); Check();
        }
        var bodySave = PartMapper.ToSaveData(states["body"], body.transform);
        var mountSave = PartMapper.ToSaveData(states["mount"], mount.transform);
        var cameraSave = PartMapper.ToSaveData(states["camera"], camera.transform);
        body.transform.localScale = Vector3.one;
        PartMapper.ApplyToView(bodySave, body, registry);
        PartMapper.ApplyToView(mountSave, mount, registry);
        PartMapper.ApplyToView(cameraSave, camera, registry); Check();
        bus.Publish(new PartSocketDetachRequest { PartInstanceId = "mount" });
        Require(Vector3.Distance(mount.transform.lossyScale, mountScale) < .00001f, "Detach changed the mount size.");
        Attach(bus, "mount", "body", GoProPartsSetup.BodySocketId); Check();
        bus.Publish(new CommitBodyCustomizationRequest { InstanceId = "body" });
        bodies.TryOpen("body", out edit);
        var reset = edit.Current; reset.Scale = Vector3.one;
        bodies.Preview(edit, reset); bus.Publish(new CommitBodyCustomizationRequest { InstanceId = "body" }); Check();
        var history = (UndoRedoService)typeof(Clean_AssemblySystem).GetField("_undoRedo", Hidden).GetValue(assembly);
        history.Initialize();
        reset.Scale = new Vector3(.65f, 1.8f, 2.2f);
        bus.Publish(new SetBodyCustomizationRequest { InstanceId = "body", State = reset }); Check();
        assembly.Undo(); await WaitForHistory(history); Check();
        Require(Vector3.Distance(body.transform.localScale, Vector3.one) < .00001f, "Undo did not restore body scale.");
        assembly.Redo(); await WaitForHistory(history); Check();
        Require(Vector3.Distance(body.transform.localScale, reset.Scale) < .00001f, "Redo did not restore body scale.");
        bodies.TryOpen("body", out edit); reset.Scale = Vector3.one;
        bodies.Preview(edit, reset); bus.Publish(new CommitBodyCustomizationRequest { InstanceId = "body" }); Check();
    }

    private static async Task WaitForHistory(UndoRedoService history)
    {
        var field = typeof(UndoRedoService).GetField("_isRestoring", Hidden);
        for (int i = 0; i < 500 && (bool)field.GetValue(history); i++) await Task.Delay(1);
        Require(!(bool)field.GetValue(history), "History restoration timed out.");
    }
    private static PartConfig Config(string name) => AssetDatabase.LoadAssetAtPath<PartConfig>(GoProPartsSetup.ConfigFolder + "/" + name + "Config.asset");
    private static void Attach(IEventBus bus, string child, string parent, string socket) => bus.Publish(new PartSocketAttachRequest
    { PartInstanceId = child, AttachedPartId = parent, AttachedSocketId = socket, Timestamp = DateTime.UtcNow });

    private static void VerifyAuthoredUI()
    {
        var active = SceneManager.GetActiveScene();
        Scene temporary = default;
        bool opened = false;
        try
        {
        var owner = Resources.FindObjectsOfTypeAll<CameraMountAdjustmentView>().FirstOrDefault(v => v.gameObject.scene.IsValid() && !EditorSceneManager.IsPreviewScene(v.gameObject.scene));
        if (owner == null)
        {
            temporary = EditorSceneManager.OpenScene("Assets/Scenes/ConstructorScene/AssemblyCoreScene.unity", OpenSceneMode.Additive);
            opened = true;
            owner = temporary.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CameraMountAdjustmentView>(true)).FirstOrDefault();
        }
        Require(owner != null, "Authored camera-mount property panel missing from loaded assembly scene.");
        var data = new SerializedObject(owner); var controls = (GameObject)data.FindProperty("controls").objectReferenceValue;
        var handles = data.FindProperty("handles"); Require(handles.arraySize == 2, "Expected two authored XR rotation handles.");
        foreach (string method in new[] { "YawMinus", "YawPlus", "TiltMinus", "TiltPlus", "ResetAngles", "ToggleGizmo" })
            Require(controls.GetComponentsInChildren<Button>(true).Any(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount())
                .Any(i => b.onClick.GetPersistentTarget(i) == owner && b.onClick.GetPersistentMethodName(i) == method)), "Button not wired: " + method);
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(temporary, true);
            if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
        }
    }

    private static void VerifyHandles(Scene scene, DronePartView mount, CameraMountAdjustmentService service,
        IEventBus bus, InspectorService inspector, SelectionService selection)
    {
        var root = new GameObject("GoProHandleVerification", typeof(PartPanelUI)); SceneManager.MoveGameObjectToScene(root, scene);
        var owner = root.AddComponent<CameraMountAdjustmentView>();
        GameObject Child(string name) { var go = new GameObject(name); go.transform.SetParent(root.transform, false); return go; }
        var controls = Child("Controls"); var content = Child("Fitting"); var standard = Child("Standard"); var gizmo = Child("Gizmo").transform;
        var text = new GameObject("Values", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>(); text.transform.SetParent(root.transform, false);
        var handles = new CameraMountRotationHandle[2];
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject("Handle" + i, typeof(SphereCollider)); go.transform.SetParent(gizmo, false);
            handles[i] = go.AddComponent<CameraMountRotationHandle>();
            typeof(CameraMountRotationHandle).GetField("axis", Hidden).SetValue(handles[i], i);
        }
        void Set(string name, object value) => typeof(CameraMountAdjustmentView).GetField(name, Hidden).SetValue(owner, value);
        Set("controls", controls); Set("fittingContent", content); Set("standardSections", new[] { standard });
        Set("values", text); Set("gizmoLabel", text); Set("gizmo", gizmo); Set("handles", handles);
        owner.Construct(inspector, service, bus); selection.Select(new SelectionTarget(SelectionType.Part, "mount"));
        Require(controls.activeSelf && content.activeSelf && !standard.activeSelf, "Mount angle panel did not open.");
        service.TryOpen("mount", out var before); var angle = before.Part.CameraMountAngles;
        owner.YawPlus(); owner.TiltMinus();
        service.TryOpen("mount", out var after);
        Require(after.Part.CameraMountAngles == angle + new Vector2(5, -5), "Property-panel buttons failed.");
        owner.ResetAngles(); Require(after.Part.CameraMountAngles == Vector2.zero, "Reset angles failed.");
        owner.ToggleGizmo(); Require(gizmo.gameObject.activeSelf && gizmo.parent == null && gizmo.localScale == Vector3.one,
            "Gizmo visibility or physical scale is incorrect.");
        var hand = Child("Hand").AddComponent<XRDirectInteractor>();
        for (int axis = 0; axis < 2; axis++)
        {
            service.TryOpen("mount", out before); angle = before.Part.CameraMountAngles;
            var pivot = before.Geometry.UpperPivot.position;
            var worldAxis = mount.transform.TransformDirection(axis == 0 ? Vector3.up : Quaternion.AngleAxis(angle.x, Vector3.up) * Vector3.right);
            var radius = mount.transform.TransformDirection(Quaternion.AngleAxis(angle.x, Vector3.up) * Vector3.forward) * .065f;
            hand.transform.position = pivot + radius;
            var h = handles[axis];
            typeof(CameraMountRotationHandle).GetMethod("OnSelectEntered", Hidden | BindingFlags.DeclaredOnly).Invoke(h,
                new object[] { new SelectEnterEventArgs { interactorObject = hand, interactableObject = h } });
            Require(h.IsSelectableBy((IXRSelectInteractor)hand), "Selected handle invalidates its own ongoing selection.");
            hand.transform.position = pivot + Quaternion.AngleAxis(12, worldAxis) * radius;
            h.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            service.TryOpen("mount", out after); var visible = after.Part.CameraMountAngles;
            Require(Mathf.Abs(visible[axis] - angle[axis] - 12) < .01f && Mathf.Abs(visible[1 - axis] - angle[1 - axis]) < .01f,
                "XR rotation handle changed the wrong angle.");
            hand.transform.position = Vector3.one * -20;
            typeof(CameraMountRotationHandle).GetMethod("OnSelectExited", Hidden | BindingFlags.DeclaredOnly).Invoke(h,
                new object[] { new SelectExitEventArgs { interactorObject = hand, interactableObject = h } });
            Require(after.Part.CameraMountAngles == visible, "Release changed the last visible angle.");
        }
        owner.ToggleProperties(); Require(standard.activeSelf && !content.activeSelf && !gizmo.gameObject.activeSelf, "Property page toggle did not hide handles.");
        selection.Clear(); Require(!controls.activeSelf && standard.activeSelf && !gizmo.gameObject.activeSelf, "Panel/handles stayed active after deselection.");
    }

    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class Activity : IUserActivityService { public float IdleTime => 0; public void NotifyActivity() { } }
    private sealed class Logger : IAppLogger
    {
        public bool IsDebugEnabled => false; public void Initialize() { } public void Log(string message) { }
        public void LogWarning(string message) { } public void LogError(string message) => throw new InvalidOperationException(message);
    }
}
#endif
