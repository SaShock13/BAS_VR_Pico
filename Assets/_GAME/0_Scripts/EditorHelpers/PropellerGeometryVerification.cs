#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class PropellerGeometryVerification
{
    [MenuItem("Tools/BAS VR/Validation/Verify Geometry And Settings")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run in Edit Mode.");
        var mesh = FlightDamage.CreateDiskMesh();
        var rotor = new GameObject("Validation test rotor");
        var guard = new GameObject("Validation test guard");
        try
        {
            rotor.transform.localScale = new Vector3(.1f, .01f, .1f);
            var disk = rotor.AddComponent<MeshCollider>();
            disk.convex = true;
            disk.sharedMesh = mesh;
            var wall = guard.AddComponent<BoxCollider>();
            wall.size = new Vector3(.01f, .05f, .2f);

            var method = typeof(PropellerGeometryValidator).GetMethod("Intersects",
                BindingFlags.Static | BindingFlags.NonPublic);
            bool Hit()
            {
                Physics.SyncTransforms();
                return (bool)method.Invoke(null, new object[]
                    { new List<Collider> { disk }, new List<Collider> { wall } });
            }
            guard.transform.position = new Vector3(.2f, 0, 0);
            Check(!Hit(), "Separated guard must pass.");
            guard.transform.position = new Vector3(.08f, 0, 0);
            Check(Hit(), "Intrusion into the swept disk must fail.");
            guard.transform.position = new Vector3(.08f, .08f, 0);
            Check(!Hit(), "Guard above the disk must pass.");
            guard.transform.position = new Vector3(.1048f, 0, 0);
            Check(!Hit(), "Sub-millimetre contact must stay within tolerance.");

        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rotor);
            UnityEngine.Object.DestroyImmediate(guard);
            UnityEngine.Object.DestroyImmediate(mesh);
        }

        VerifyErrorTint();
        VerifyTutorialMenuClosure();

        foreach (var path in new[] { "Assets/Scenes/BootMenu.unity",
            MenuNavigationService.ConstructorScenePath, "Assets/Scenes/FlightScenes/FlightCoreScene.unity" })
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (var view in scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<GraphicsSettingsPageView>(true)))
                {
                    var data = new SerializedObject(view);
                    var page = data.FindProperty("validationPage").objectReferenceValue as GameObject;
                    Check(page != null && page.GetComponent<ValidationSettingsPageView>() != null, path + ": page missing");
                    Check(page.GetComponentsInChildren<Toggle>(true).Length == 2, path + ": two toggles required");
                    Check(page.GetComponentsInChildren<Button>(true).Any(button =>
                        button.onClick.GetPersistentMethodName(0) == nameof(GraphicsSettingsPageView.CloseValidation)),
                        path + ": back binding missing");
                }
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }
        Debug.Log("PASS: propeller disk intrusion, clearance, contact tolerance, temporary collision shapes, validation menus and tutorial menu closure.");
    }

    private static void VerifyErrorTint()
    {
        var node = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            var renderer = node.GetComponent<Renderer>();
            var properties = new MaterialPropertyBlock();
            properties.SetColor(ShaderIds.BaseColor, Color.green);
            properties.SetFloat(ShaderIds.Smoothness, 0.37f);
            renderer.SetPropertyBlock(properties);
            var tint = new GeometryErrorTint();
            tint.Add(renderer);
            tint.SetVisible(true);
            renderer.GetPropertyBlock(properties, 0);
            Check(properties.GetColor(ShaderIds.BaseColor) == Color.red, "Error pulse must turn material slots red.");
            tint.Suspend();
            renderer.GetPropertyBlock(properties);
            properties.SetColor(ShaderIds.BaseColor, Color.blue);
            renderer.SetPropertyBlock(properties);
            tint.Resume();
            tint.SetVisible(false);
            renderer.GetPropertyBlock(properties);
            Check(properties.GetColor(ShaderIds.BaseColor) == Color.blue, "Pulse must preserve appearance edits.");
            Check(Mathf.Abs(properties.GetFloat(ShaderIds.Smoothness) - 0.37f) < 0.001f,
                "Pulse must preserve unrelated material properties.");
            renderer.GetPropertyBlock(properties, 0);
            Check(properties.isEmpty, "Pulse must restore empty per-material overrides.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(node);
        }
    }

    private static void VerifyTutorialMenuClosure()
    {
        var host = new GameObject("Tutorial menu check");
        var panel = new GameObject("Settings panel", typeof(CanvasGroup));
        var bus = new EventBus(new ConsoleLogger(), new Zenject.DiContainer());
        bus.Initialize();
        try
        {
            var menu = host.AddComponent<LeftHandMenu>();
            menu.Construct(new Zenject.DiContainer(), bus);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            foreach (TutorialKind kind in Enum.GetValues(typeof(TutorialKind)))
            {
                panel.SetActive(true);
                typeof(LeftHandMenu).GetField("_visibleMenu", flags).SetValue(menu, panel);
                typeof(LeftHandMenu).GetField("_shownFromHand", flags).SetValue(menu, true);
                bus.Publish(new StartTutorialRequest { Kind = kind });
                Check(!menu.MenuEnabled && !panel.activeSelf,
                    "Selecting " + kind + " must hide the settings panel.");
                Check(!panel.GetComponent<CanvasGroup>().blocksRaycasts, "Hidden settings must release UI rays.");
            }
            // Edit Mode does not run the full MonoBehaviour lifecycle for this test component.
            typeof(LeftHandMenu).GetMethod("OnDestroy", flags).Invoke(menu, null);
            UnityEngine.Object.DestroyImmediate(host);
            Check(bus.GetSubscriberCount<StartTutorialRequest>() == 0, "Tutorial menu subscription leaked.");
        }
        finally
        {
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(panel);
            bus.Dispose();
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
#endif
