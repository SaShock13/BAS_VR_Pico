#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Regression checks use an isolated PhysX preview world; never enter Play Mode or touch saved scenes.
public static class WinchPhysicsVerification
{
    [MenuItem("Tools/BAS VR/Verify Winch Physics")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var drone = new GameObject("Verification Drone");
            SceneManager.MoveGameObjectToScene(drone, scene);
            drone.transform.position = new Vector3(0f, 3f, 0f);
            var body = drone.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            drone.AddComponent<BoxCollider>().size = Vector3.one * .1f;
            var mountObject = new GameObject("Winch Mount");
            mountObject.transform.SetParent(drone.transform, false);
            var mount = mountObject.AddComponent<WinchMount>();
            mount.CableMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_GAME/Prefabs/NewParts/Winch/Winch.mat");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(cube, scene);
            cube.transform.localScale = Vector3.one * .2f;
            cube.transform.position = new Vector3(50f, 0f, 50f);
            var cargoBody = cube.AddComponent<Rigidbody>();
            cargoBody.mass = .15f;
            cargoBody.useGravity = false;
            var cargo = cube.AddComponent<Cargo>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(Cargo).GetMethod("Awake", flags).Invoke(cargo, null);
            var winch = drone.AddComponent<FlightWinch>();
            winch.Initialize(body, mount, cargo);
            var nodes = (Rigidbody[])typeof(FlightWinch).GetField("_segments", flags).GetValue(winch);
            var tick = typeof(FlightWinch).GetMethod("FixedUpdate", flags);
            var length = typeof(FlightWinch).GetField("_length", flags);
            var physics = scene.GetPhysicsScene();
            float peakSpeed = 0f;

            void Step(float seconds, Vector3 velocity = default, float yawSpeed = 0f)
            {
                for (int step = 0; step < Mathf.CeilToInt(seconds / Time.fixedDeltaTime); step++)
                {
                    if (velocity != Vector3.zero || yawSpeed != 0f)
                    {
                        body.MovePosition(body.position + velocity * Time.fixedDeltaTime);
                        body.MoveRotation(body.rotation * Quaternion.Euler(0f, yawSpeed * Time.fixedDeltaTime, 0f));
                    }
                    tick.Invoke(winch, null);
                    physics.Simulate(Time.fixedDeltaTime);
                    if (winch.SuspendedMass <= 0f) continue;
                    var exit = mount.transform.TransformPoint(mount.CableExit);
                    foreach (var node in nodes)
                    {
                        peakSpeed = Mathf.Max(peakSpeed, node.linearVelocity.magnitude);
                        if (!float.IsFinite(node.position.x) || Vector3.Distance(node.position, exit) > .23f)
                            throw new Exception("Cable starts from an old location or exceeds its 20cm reach.");
                    }
                }
            }

            void MoveStowedDrone(Vector3 position, Quaternion rotation)
            {
                body.interpolation = RigidbodyInterpolation.None;
                drone.transform.SetPositionAndRotation(position, rotation);
                body.position = position;
                body.rotation = rotation;
                Physics.SyncTransforms();
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            var locations = new[] { new Vector3(20f, 3f, -15f), new Vector3(-40f, 5f, 30f), new Vector3(9f, 7f, 8f) };
            for (int cycle = 0; cycle < locations.Length; cycle++)
            {
                MoveStowedDrone(locations[cycle], Quaternion.Euler(0f, 70f * cycle, 0f));
                winch.Toggle();
                var exit = mount.transform.TransformPoint(mount.CableExit);
                foreach (var node in nodes)
                    if (Vector3.Distance(node.position, exit) > .021f ||
                        Vector3.Distance(node.transform.position, node.position) > .001f)
                        throw new Exception("Reactivation restored a stale physical/render pose.");
                Step(2.5f);
                winch.Toggle();
                Step(2.5f);
                if (winch.SuspendedMass != 0f) throw new Exception("Cable did not stow.");
            }
            if (peakSpeed > 1f) throw new Exception($"Deployment has an impulse spike: {peakSpeed} m/s.");

            // Start the next deployment while the drone is already translating and turning.
            var velocity = new Vector3(.35f, 0f, .2f);
            Step(.5f, velocity, 30f);
            winch.Toggle();
            Step(2.5f, velocity, 30f);
            winch.Toggle();
            Step(2.5f, velocity, 30f);
            Step(.2f);
            if (peakSpeed > 1.5f) throw new Exception($"Moving deployment has an impulse spike: {peakSpeed} m/s.");

            // Catch a sleeping cube during extension through the automatic contact path.
            winch.Toggle();
            Step(.5f);
            cargoBody.position = nodes[nodes.Length - 1].position + Vector3.down * .105f;
            cube.transform.position = cargoBody.position;
            Physics.SyncTransforms();
            cargoBody.Sleep();
            tick.Invoke(winch, null);
            if (!cargo.IsAttached || Mathf.Abs(winch.SuspendedMass - .195f) > .0001f)
                throw new Exception("Tip contact did not automatically capture the sleeping cargo.");
            float caughtLength = (float)length.GetValue(winch);
            Step(.5f);
            if (Mathf.Abs((float)length.GetValue(winch) - caughtLength) > .00001f)
                throw new Exception("Cable keeps extending after capture.");
            winch.Toggle();
            if (cargo.IsAttached) throw new Exception("Release did not detach cargo.");
            cube.transform.position = new Vector3(50f, 0f, 50f);
            cargoBody.position = cube.transform.position;
            Step(2.5f);

            // A sensor crossing the whole cube between physics steps must also register.
            var center = cargoBody.position;
            if (!cargo.TouchesHook(center + Vector3.up * .4f, center - Vector3.up * .4f, .015f))
                throw new Exception("Swept hook contact misses cargo between physics steps.");
            if (!cargo.TouchesHook(center + new Vector3(.11f, .4f, 0f), center + new Vector3(.11f, -.4f, 0f), .015f))
                throw new Exception("Swept hook contact misses a grazing sphere contact.");
            if (cargo.TouchesHook(center + new Vector3(.12f, .4f, 0f), center + new Vector3(.12f, -.4f, 0f), .015f))
                throw new Exception("Swept hook captures a near miss outside its radius.");
            if (cargo.TouchesHook(center + Vector3.right, center + Vector3.right + Vector3.up, .015f))
                throw new Exception("Hook captures cargo without contact.");
            Debug.Log($"Winch physics verification passed: 3 relocated cycles plus moving/turning deployment, peak speed {peakSpeed:F3}m/s, sleeping-cargo capture, fixed length, release, centred/grazing swept contacts and near misses.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif
