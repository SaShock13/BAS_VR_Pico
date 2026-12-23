#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Zenject;
using Object = UnityEngine.Object;

public static class PhotoSessionVerification
{
    [MenuItem("Tools/BAS VR/Verify Photo Session")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        Check(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == PhotoSessionService.ScenePath), "Photo scene missing from Build Settings.");
        Check(LayerMask.NameToLayer("PhotoDrone") >= 8, "Missing dedicated photo layer.");
        foreach (float aspect in new[] { .1f, .5f, 1f, 1.8f, 2f, 5f })
        {
            var size = PhotoCapture.Size(aspect);
            Check(size.x > 0 && size.y > 0 && size.x <= 1280 && size.y <= 1280, "Unbounded capture resolution.");
        }
        var original = SceneManager.GetActiveScene();
        var photo = EditorSceneManager.OpenScene(PhotoSessionService.ScenePath, OpenSceneMode.Additive);
        try
        {
            var roots = photo.GetRootGameObjects();
            Check(roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).Count() == 1, "Photo scene must have only the XR camera.");
            Check(!roots.SelectMany(r => r.GetComponentsInChildren<DronePartView>(true)).Any(), "Assembly behaviours found in photo scene.");
            Check(roots.SelectMany(r => r.GetComponentsInChildren<Transform>(true)).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "Missing scripts in photo scene.");
            Check(roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)).Where(b => b != null && b.GetType().Namespace?.Contains(".Locomotion") == true).All(b => !b.enabled), "Locomotion can move/fall in the empty studio.");
            var context = roots.SelectMany(r => r.GetComponentsInChildren<SceneContext>(true)).Single();
            var container = new DiContainer();
            container.Bind<Context>().FromInstance(context);
            foreach (var installer in context.Installers) { container.Inject(installer); installer.InstallBindings(); }
            Check(container.ResolveAll<IInitializable>().Any(s => s is PhotoStudioService), "Photo scene application service is unresolved.");
            container.Inject(roots.SelectMany(r => r.GetComponentsInChildren<PhotoStudioView>(true)).Single());
        }
        finally { EditorSceneManager.CloseScene(photo, true); }

        var scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scratch);
        Material red = null, green = null;
        Texture2D image = null;
        PhotoDroneVisual visual = null;
        try
        {
            red = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            red.SetColor("_BaseColor", Color.red);
            green = new Material(red);
            green.SetColor("_BaseColor", Color.green);
            var subject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            subject.GetComponent<Renderer>().sharedMaterial = red;
            var outlineRoot = new GameObject("Outline");
            outlineRoot.transform.SetParent(subject.transform, false);
            var outline = GameObject.CreatePrimitive(PrimitiveType.Cube);
            outline.transform.SetParent(outlineRoot.transform, false);
            outline.GetComponent<Renderer>().sharedMaterial = green;
            visual = PhotoDroneVisual.Create(subject.GetComponentsInChildren<Renderer>(), "test-return");
            Check(visual.GetComponentsInChildren<MeshRenderer>(true).Length == 1, "Selection outline leaked into visual snapshot.");
            Check(visual.GetComponentsInChildren<Collider>(true).Length == 0 && visual.GetComponentsInChildren<XRBaseInteractable>(true).Length == 0,
                "Photo snapshot must not include physics or assembly interaction.");
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true)) renderer.gameObject.layer = LayerMask.NameToLayer("PhotoDrone");
            visual.gameObject.SetActive(true);
            subject.SetActive(false);
            var background = GameObject.CreatePrimitive(PrimitiveType.Cube);
            background.transform.position = new Vector3(0, 0, 1);
            background.transform.localScale = new Vector3(20, 20, .1f);
            background.GetComponent<Renderer>().sharedMaterial = green;
            var source = new GameObject("Test current camera", typeof(Camera)).GetComponent<Camera>();
            source.enabled = false;
            source.transform.position = new Vector3(0, 0, -3);
            source.aspect = 1;
            var previous = RenderTexture.active;
            var bytes = PhotoCapture.Render(source);
            Check(RenderTexture.active == previous, "Capture did not restore the active render target.");
            Check(scratch.GetRootGameObjects().All(g => g.name != "Photo capture camera"), "Capture camera leaked.");
            image = new Texture2D(2, 2);
            Check(image.LoadImage(bytes), "Capture is not a valid PNG.");
            var center = image.GetPixel(image.width / 2, image.height / 2);
            var corner = image.GetPixel(10, 10);
            Check(center.r > .4f && center.g < .15f && center.b < .15f, "Photo subject not rendered correctly.");
            Check(corner.r < .02f && corner.g < .02f && corner.b < .02f, "Non-drone geometry leaked into black background.");
            Check(PhotoDroneVisual.Take() == visual && PhotoDroneVisual.Pending == null, "Visual transfer ownership failed.");
        }
        finally
        {
            if (visual != null) Object.DestroyImmediate(visual.gameObject);
            if (image != null) Object.DestroyImmediate(image);
            if (red != null) Object.DestroyImmediate(red);
            if (green != null) Object.DestroyImmediate(green);
            SceneManager.SetActiveScene(original);
            EditorSceneManager.CloseScene(scratch, true);
        }
        foreach (string path in new[] { MenuNavigationService.ConstructorScenePath, "Assets/Scenes/HangarScene.unity" })
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var button = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PhotoSessionEntryView>(true)).Single();
                Check(button.GetComponent<UnityEngine.UI.Button>().onClick.GetPersistentEventCount() == 0, "Photo entry retained a template button action.");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
        Debug.Log("PASS Photo Session: scene bindings, visual-only transfer, outline exclusion, black-background PNG, UI exclusion, resolution bounds and menu entries.");
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
#endif
