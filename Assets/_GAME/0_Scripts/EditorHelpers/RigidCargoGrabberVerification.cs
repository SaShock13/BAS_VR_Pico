#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;

public static class RigidCargoGrabberVerification
{
    [MenuItem("Tools/BAS VR/Verify Rigid Grabber Physics")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        RigidCargoGrabberSetup.Verify();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var drone = new GameObject("Verification Drone");
            SceneManager.MoveGameObjectToScene(drone, scene);
            drone.transform.position = Vector3.up * 2f;
            var body = drone.AddComponent<Rigidbody>();
            body.isKinematic = true;
            var mount = drone.AddComponent<WinchMount>();
            mount.RigidCapture = true;
            mount.RigidReach = .05f;
            var capturePoint = new GameObject("CargoAttachPoint").transform;
            capturePoint.SetParent(drone.transform, false);
            capturePoint.localPosition = mount.CableExit + Vector3.down * mount.RigidReach;
            mount.RigidCargoAnchor = capturePoint;
            mount.CaptureRadius = .001f;
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(cube, scene);
            cube.transform.localScale = Vector3.one * .2f;
            var cargoBody = cube.AddComponent<Rigidbody>();
            cargoBody.mass = .15f;
            var cargo = cube.AddComponent<Cargo>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(Cargo).GetMethod("Awake", flags).Invoke(cargo, null);
            var grabber = drone.AddComponent<FlightWinch>();
            grabber.Initialize(body, mount, cargo);
            var tick = typeof(FlightWinch).GetMethod("FixedUpdate", flags);
            if (typeof(FlightWinch).GetField("_cable", flags).GetValue(grabber) != null)
                throw new Exception("Rigid grabber created a cable.");

            void PlaceCargo(float gap)
            {
                var exit = mount.transform.TransformPoint(mount.CableExit);
                var position = exit + Vector3.down * (gap + .1f);
                cube.transform.position = position;
                cargoBody.position = position;
                cargoBody.linearVelocity = Vector3.zero;
                cargoBody.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
            }

            PlaceCargo(.055f);
            grabber.Toggle();
            for (int i = 0; i < 12; i++) tick.Invoke(grabber, null);
            if (cargo.IsAttached) throw new Exception("Rigid grabber reaches beyond 5cm.");
            grabber.Toggle();
            for (int i = 0; i < 12; i++) tick.Invoke(grabber, null);
            PlaceCargo(.049f);
            tick.Invoke(grabber, null);
            if (cargo.IsAttached) throw new Exception("Rigid grabber captures without a button press.");
            grabber.Toggle();
            for (int i = 0; i < 12; i++) tick.Invoke(grabber, null);
            if (!cargo.IsAttached || Mathf.Abs(grabber.SuspendedMass - cargoBody.mass) > .0001f)
                throw new Exception("Rigid grabber did not capture or has the wrong payload mass.");
            var grip = drone.GetComponent<ConfigurableJoint>();
            if (grip == null || grip.connectedBody != cargoBody || grip.angularXMotion != ConfigurableJointMotion.Locked)
                throw new Exception("Rigid connection is not attached directly to the drone.");
            var localPosition = drone.transform.InverseTransformPoint(cargoBody.position);
            var relativeRotation = Quaternion.Inverse(body.rotation) * cargoBody.rotation;
            float peakOffsetError = 0f;
            float peakAngleError = 0f;
            var physics = scene.GetPhysicsScene();
            for (int i = 0; i < Mathf.CeilToInt(2f / Time.fixedDeltaTime); i++)
            {
                body.MovePosition(body.position + new Vector3(.3f, .05f, .15f) * Time.fixedDeltaTime);
                body.MoveRotation(body.rotation * Quaternion.Euler(0f, 20f * Time.fixedDeltaTime, 0f));
                tick.Invoke(grabber, null);
                physics.Simulate(Time.fixedDeltaTime);
                peakOffsetError = Mathf.Max(peakOffsetError,
                    Vector3.Distance(drone.transform.InverseTransformPoint(cargoBody.position), localPosition));
                peakAngleError = Mathf.Max(peakAngleError,
                    Quaternion.Angle(Quaternion.Inverse(body.rotation) * cargoBody.rotation, relativeRotation));
            }
            if (peakOffsetError > .003f || peakAngleError > 1f)
                throw new Exception($"Rigid cargo swings: offset {peakOffsetError}, angle {peakAngleError}.");
            grabber.Toggle();
            if (cargo.IsAttached || grabber.SuspendedMass != 0f || drone.GetComponent<ConfigurableJoint>() != null)
                throw new Exception("Rigid release leaves a payload or constraint.");
            float releaseY = cargoBody.position.y;
            for (int i = 0; i < Mathf.CeilToInt(.5f / Time.fixedDeltaTime); i++) physics.Simulate(Time.fixedDeltaTime);
            if (cargoBody.position.y >= releaseY - .1f) throw new Exception("Released cargo does not fall.");
            Debug.Log($"Rigid grabber physics passed: 5cm limit, press-only capture, direct rigid connection, payload mass, movement/turning ({peakOffsetError:F4}m error), release.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [MenuItem("Tools/BAS VR/Verify Two Grab Input")]
    public static void VerifyInput()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var scene = EditorSceneManager.NewPreviewScene();
        InputDevice left = null, right = null;
        // Use Unity's isolated test runtime: ordinary Editor input updates do not run game actions.
        var picoLayout = InputSystem.LoadLayout("PXR_Controller").ToJson();
        var fixtureType = Type.GetType("UnityEngine.InputSystem.InputTestFixture, Unity.InputSystem.TestFramework");
        if (fixtureType == null)
        {
            EditorSceneManager.ClosePreviewScene(scene);
            throw new InvalidOperationException("Input System TestFramework is required for input verification.");
        }
        var fixture = Activator.CreateInstance(fixtureType);
        try
        {
            fixtureType.GetMethod("Setup").Invoke(fixture, null);
            InputSystem.RegisterLayout(picoLayout);
            left = InputSystem.AddDevice("PXR_Controller");
            right = InputSystem.AddDevice("PXR_Controller");
            InputSystem.SetDeviceUsage(left, CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right, CommonUsages.RightHand);
            var owner = new GameObject("Verification Input");
            SceneManager.MoveGameObjectToScene(owner, scene);
            var input = owner.AddComponent<DroneDebugInput>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(DroneDebugInput).GetMethod("Awake", flags).Invoke(input, null);
            var leftAction = (InputAction)typeof(DroneDebugInput).GetField("_winchLeft", flags).GetValue(input);
            var rightAction = (InputAction)typeof(DroneDebugInput).GetField("_winchRight", flags).GetValue(input);
            leftAction.Enable();
            rightAction.Enable();
            var update = typeof(DroneDebugInput).GetMethod("Update", flags);
            int presses = 0;
            input.WinchActionRequested += () => presses++;
            void Grips(float l, float r)
            {
                InputSystem.QueueDeltaStateEvent((AxisControl)left["grip"], l);
                InputSystem.QueueDeltaStateEvent((AxisControl)right["grip"], r);
                InputSystem.Update();
                update.Invoke(input, null);
            }
            Grips(1f, 0f);
            if (presses != 0) throw new Exception("One Grab triggers capture.");
            Grips(1f, 1f);
            if (presses != 1) throw new Exception("Two Grabs do not trigger capture.");
            for (int i = 0; i < 10; i++) Grips(1f, 1f);
            Grips(1f, 0f);
            Grips(1f, 1f);
            if (presses != 1) throw new Exception("Held/re-pressed single Grab repeats capture.");
            Grips(0f, 0f);
            Grips(1f, 1f);
            if (presses != 2) throw new Exception("Releasing both Grabs does not rearm the action.");
            Grips(0f, 0f);
            if (leftAction.bindings.Count != 1 || rightAction.bindings.Count != 1 ||
                leftAction.bindings[0].path != "<XRController>{LeftHand}/grip" ||
                rightAction.bindings[0].path != "<XRController>{RightHand}/grip")
                throw new Exception("Grab actions retain other button bindings.");
            Debug.Log("Two Grab input passed on PICO layouts: single hand ignored, one action per hold, both-release rearm, only grip bindings.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            if (left != null) InputSystem.RemoveDevice(left);
            if (right != null) InputSystem.RemoveDevice(right);
            fixtureType.GetMethod("TearDown").Invoke(fixture, null);
        }
    }
}
#endif
