#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Exercises the real prefabs in isolated PhysX worlds without entering Play Mode.
public static class DroneAttachmentPhysicsVerification
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly MethodInfo Tick = typeof(FlightWinch).GetMethod("FixedUpdate", Private);
    private static readonly MethodInfo Render = typeof(FlightWinch).GetMethod("LateUpdate", Private);

    private sealed class Rig : IDisposable
    {
        public readonly Scene Scene;
        public readonly Rigidbody Drone;
        public readonly WinchMount Mount;
        public readonly FlightWinch Winch;
        public readonly Cargo Cargo;
        public readonly Rigidbody Payload;
        public Rigidbody Tip => ((Rigidbody[])typeof(FlightWinch).GetField("_segments", Private).GetValue(Winch))[0];
        public ConfigurableJoint Grip => (ConfigurableJoint)typeof(FlightWinch).GetField("_grip", Private).GetValue(Winch);
        public GameObject Cable => (GameObject)typeof(FlightWinch).GetField("_cable", Private).GetValue(Winch);

        public Rig(string path)
        {
            Scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var drone = new GameObject("Attachment Verification Drone");
                SceneManager.MoveGameObjectToScene(drone, Scene);
                drone.transform.position = new Vector3(7f, 3f, -4f);
                Drone = drone.AddComponent<Rigidbody>();
                Drone.isKinematic = true;
                drone.AddComponent<BoxCollider>().size = Vector3.one * .05f;
                var part = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), Scene);
                PrefabUtility.UnpackPrefabInstance(part, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                part.transform.SetParent(drone.transform, false);
                // Match FlightSceneBootsttrap's handoff from assembly to root-body physics.
                UnityEngine.Object.DestroyImmediate(part.GetComponent<XRGrabInteractable>());
                UnityEngine.Object.DestroyImmediate(part.GetComponent<Rigidbody>());
                Mount = part.GetComponent<WinchMount>();
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SceneManager.MoveGameObjectToScene(cube, Scene);
                cube.transform.localScale = Vector3.one * .04f;
                cube.transform.position = new Vector3(50f, 2f, 50f);
                Payload = cube.AddComponent<Rigidbody>();
                Payload.mass = .15f;
                Payload.useGravity = false;
                Cargo = cube.AddComponent<Cargo>();
                typeof(Cargo).GetMethod("Awake", Private).Invoke(Cargo, null);
                Winch = drone.AddComponent<FlightWinch>();
                Winch.Initialize(Drone, Mount, Cargo);
            }
            catch { EditorSceneManager.ClosePreviewScene(Scene); throw; }
        }

        public void PlaceCargo(Vector3 center)
        {
            Payload.transform.position = center;
            Payload.position = center;
            Payload.linearVelocity = Payload.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        public void Step(int count, bool moving = false)
        {
            // Editor preview simulation has no Player interpolation pass. Publish the
            // physics pose directly so render/anchor assertions observe the current step.
            if (Cable != null && Cable.activeSelf)
                foreach (var node in Cable.GetComponentsInChildren<Rigidbody>()) node.interpolation = RigidbodyInterpolation.None;
            for (int i = 0; i < count; i++)
            {
                if (moving)
                {
                    Drone.MovePosition(Drone.position + new Vector3(.2f, .03f, .1f) * Time.fixedDeltaTime);
                    Drone.MoveRotation(Drone.rotation * Quaternion.Euler(0f, 15f * Time.fixedDeltaTime, 0f));
                }
                Tick.Invoke(Winch, null);
                Scene.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
                Render.Invoke(Winch, null);
            }
        }

        public void Dispose() => EditorSceneManager.ClosePreviewScene(Scene);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    [MenuItem("Tools/BAS VR/Verify Imported Attachment Physics")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        DroneAttachmentModelSetup.Verify();
        VerifyWinch();
        VerifyRigid();
    }

    public static void VerifyWinch()
    {
        using var rig = new Rig(DroneAttachmentModelSetup.WinchPath);
        var mount = rig.Mount;
        var parent = mount.HookVisual.parent;
        var stowed = mount.HookVisual.localPosition;
        var world = mount.HookVisual.position;
        Require(mount.HookVisual.gameObject.activeInHierarchy && !rig.Cable.activeSelf, "Stowed lower model is hidden or cable is active.");
        rig.Winch.Toggle();
        Require(Vector3.Distance(world, mount.HookVisual.position) < .00001f, "Activation teleports the hook visual.");
        Require(mount.HookVisual.parent == rig.Tip.transform, "Lower model did not move onto the last cable body.");
        Require(Vector3.Distance(rig.Winch.CapturePoint, mount.HookCargoAnchor.position) < .0001f,
            "Capture sensor is not on the lower ring.");
        Require(Vector3.Distance(rig.Winch.CapturePoint, mount.HookCableAnchor.position) > .04f,
            "Cargo capture still happens at the top eye.");
        Require(mount.HookCollider.attachedRigidbody == rig.Tip, "Hook collision shape is still rigidly part of drone.");
        rig.Step(125);
        float extension = Vector3.Distance(mount.transform.TransformPoint(mount.CableExit), mount.HookCableAnchor.position);
        Require(extension > .185f && extension < .215f, "Visible cable does not extend to approximately 20cm: " + extension);
        var line = rig.Cable.GetComponent<LineRenderer>();
        Require(line.positionCount == 2 && Vector3.Distance(line.GetPosition(1), mount.HookCableAnchor.position) < .002f,
            "Flexible cable endpoint is not on the upper hook eye.");

        rig.PlaceCargo(mount.HookCableAnchor.position + Vector3.up * .01f);
        Tick.Invoke(rig.Winch, null);
        Require(!rig.Cargo.IsAttached, "Cargo was captured at the upper eye instead of lower ring.");
        rig.PlaceCargo(rig.Winch.CapturePoint + Vector3.down * .021f);
        Tick.Invoke(rig.Winch, null);
        Require(rig.Cargo.IsAttached && rig.Grip != null, "Lower-ring contact did not capture cargo.");
        var grip = rig.Grip;
        Require(Vector3.Distance(grip.transform.TransformPoint(grip.anchor), mount.HookCargoAnchor.position) < .0001f,
            "Cargo joint owner anchor is not at lower ring.");
        Require(grip.angularXMotion == ConfigurableJointMotion.Limited && grip.angularYMotion == ConfigurableJointMotion.Limited &&
            grip.angularZMotion == ConfigurableJointMotion.Limited && Mathf.Abs(grip.lowAngularXLimit.limit + 20f) < .001f &&
            Mathf.Abs(grip.highAngularXLimit.limit - 20f) < .001f && Mathf.Abs(grip.angularYLimit.limit - 20f) < .001f &&
            Mathf.Abs(grip.angularZLimit.limit - 20f) < .001f, "Winch cargo does not have ±20 degree angular limits.");
        float peakSeparation = 0f;
        float peakPhysicsSeparation = 0f;
        var attachedRotation = Quaternion.Inverse(rig.Tip.rotation) * rig.Payload.rotation;
        float peakSwing = 0f;
        rig.Payload.useGravity = true;
        for (int i = 0; i < 100; i++)
        {
            rig.Step(1, true);
            peakSeparation = Mathf.Max(peakSeparation, Vector3.Distance(
                grip.transform.TransformPoint(grip.anchor), rig.Payload.transform.TransformPoint(grip.connectedAnchor)));
            peakPhysicsSeparation = Mathf.Max(peakPhysicsSeparation, Vector3.Distance(
                rig.Tip.position + rig.Tip.rotation * Vector3.Scale(grip.anchor, rig.Tip.transform.lossyScale),
                rig.Payload.position + rig.Payload.rotation * Vector3.Scale(grip.connectedAnchor, rig.Payload.transform.lossyScale)));
            peakSwing = Mathf.Max(peakSwing, Quaternion.Angle(attachedRotation, Quaternion.Inverse(rig.Tip.rotation) * rig.Payload.rotation));
        }
        foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
        {
            rig.Payload.angularVelocity = rig.Tip.rotation * axis * 2.5f;
            for (int i = 0; i < 30; i++)
            {
                rig.Step(1);
                peakSwing = Mathf.Max(peakSwing, Quaternion.Angle(attachedRotation, Quaternion.Inverse(rig.Tip.rotation) * rig.Payload.rotation));
            }
        }
        Require(peakSeparation < .006f && peakPhysicsSeparation < .006f,
            "Loaded cable joint separates at lower ring: " + peakPhysicsSeparation);
        // Combined twist and swing can exceed 20 degrees in total, while each limit stays20.
        Require(peakSwing < 35f, "Cargo angular limits are unstable under three-axis impulses: " + peakSwing);
        rig.Winch.Toggle();
        Require(!rig.Cargo.IsAttached && rig.Grip == null, "Winch release left cargo attached.");
        rig.PlaceCargo(new Vector3(50f, 2f, 50f));
        rig.Step(125);
        Require(!rig.Cable.activeSelf && mount.HookVisual.parent == parent &&
            Vector3.Distance(stowed, mount.HookVisual.localPosition) < .00001f, "Retracted hook did not restore its flush prefab pose.");

        for (int cycle = 0; cycle < 3; cycle++)
        {
            var position = new Vector3(-12f + cycle * 9f, 4f + cycle, 5f - cycle);
            var rotation = Quaternion.Euler(10f, cycle * 75f, -8f);
            rig.Drone.transform.SetPositionAndRotation(position, rotation);
            rig.Drone.position = position;
            rig.Drone.rotation = rotation;
            Physics.SyncTransforms();
            world = mount.HookVisual.position;
            rig.Winch.Toggle();
            Require(Vector3.Distance(world, mount.HookVisual.position) < .0001f, "Relocated deployment uses stale visual pose.");
            rig.Step(15);
            rig.Winch.enabled = false;
            // Ordinary runtime MonoBehaviours do not receive Editor preview lifecycle messages.
            typeof(FlightWinch).GetMethod("OnDisable", Private).Invoke(rig.Winch, null);
            Require(!rig.Cable.activeSelf && mount.HookVisual.parent == parent, "Disable leaks a detached hook.");
            rig.Winch.enabled = true;
        }
        Debug.Log($"Imported winch physics passed: flush stow, continuous deployment, 20cm cable, lower-ring capture, ±20° limits, moving load ({peakSeparation:F4}m), three-axis impulses ({peakSwing:F2}° combined swing), release and three relocated disable/re-enable cycles.");
    }

    public static void VerifyRigid()
    {
        using var rig = new Rig(DroneAttachmentModelSetup.RigidPath);
        var mount = rig.Mount;
        Require(rig.Cable == null, "Rigid grabber created cable bodies.");
        rig.PlaceCargo(rig.Winch.CapturePoint + Vector3.right * .08f);
        rig.Winch.Toggle();
        rig.Step(12);
        Require(!rig.Cargo.IsAttached && mount.RigidJaws.All(t => Quaternion.Angle(t.localRotation, Quaternion.identity) < .01f),
            "Empty close does not close all three jaws or captures a distant cargo.");
        rig.Winch.Toggle();
        rig.Step(12);
        Require(mount.RigidJaws.All(t => Quaternion.Angle(t.localRotation, Quaternion.Euler(0f, 22f, 0f)) < .01f),
            "Opening did not restore three jaws.");
        rig.PlaceCargo(rig.Winch.CapturePoint + Vector3.down * .021f);
        rig.Step(12);
        Require(!rig.Cargo.IsAttached, "Rigid grabber captures without activation.");
        rig.Winch.Toggle();
        rig.Step(12);
        Require(rig.Cargo.IsAttached && rig.Grip != null, "Closing jaws did not capture cargo at the grip point.");
        var grip = rig.Grip;
        Require(grip.gameObject == rig.Drone.gameObject && grip.angularXMotion == ConfigurableJointMotion.Locked &&
            grip.angularYMotion == ConfigurableJointMotion.Locked && grip.angularZMotion == ConfigurableJointMotion.Locked,
            "Rigid capture is not fixed directly to drone on all rotation axes.");
        Require(Vector3.Distance(grip.transform.TransformPoint(grip.anchor), mount.RigidCargoAnchor.position) < .0001f,
            "Rigid joint is not located at jaw capture point.");
        var relative = Quaternion.Inverse(rig.Drone.rotation) * rig.Payload.rotation;
        float peakAngle = 0f, peakSeparation = 0f;
        rig.Payload.useGravity = true;
        for (int i = 0; i < 100; i++)
        {
            rig.Step(1, true);
            peakAngle = Mathf.Max(peakAngle, Quaternion.Angle(relative, Quaternion.Inverse(rig.Drone.rotation) * rig.Payload.rotation));
            peakSeparation = Mathf.Max(peakSeparation, Vector3.Distance(
                grip.transform.TransformPoint(grip.anchor), rig.Payload.transform.TransformPoint(grip.connectedAnchor)));
        }
        Require(peakAngle < 1f && peakSeparation < .003f, "Rigidly held cargo swings or separates.");
        rig.Winch.Toggle();
        Require(!rig.Cargo.IsAttached && rig.Grip == null, "Opening jaws did not release cargo immediately.");
        float releaseY = rig.Payload.position.y;
        rig.Step(25);
        Require(rig.Payload.position.y < releaseY - .1f && mount.RigidJaws.All(t =>
            Quaternion.Angle(t.localRotation, Quaternion.Euler(0f, 22f, 0f)) < .01f), "Released cargo does not fall or jaws stay closed.");
        rig.Payload.useGravity = false;
        rig.PlaceCargo(rig.Winch.CapturePoint + Vector3.down * .021f);
        rig.Winch.Toggle();
        rig.Step(3);
        rig.Winch.Toggle();
        rig.Step(12);
        Require(!rig.Cargo.IsAttached, "Interrupted closing still captures cargo later.");
        Debug.Log($"Imported rigid grabber physics passed: all three jaws, press-only point capture, locked direct joint, moving payload ({peakAngle:F3}°, {peakSeparation:F4}m), release and interrupted closure.");
    }
}
#endif

