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
            // Part appearance is stored in a renderer-wide block, while slot blocks are empty.
            // The snapshot must retain the red override instead of falling back to green.
            subject.GetComponent<Renderer>().sharedMaterial = green;
            var appearance = new MaterialPropertyBlock();
            appearance.SetColor("_BaseColor", Color.red);
            subject.GetComponent<Renderer>().SetPropertyBlock(appearance);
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
            int fullRed = image.GetPixels32().Count(p => p.r > 100 && p.g < 30);
            var projectionBefore = source.projectionMatrix;
            Check(image.LoadImage(PhotoCapture.Render(source, new Rect(.25f, .25f, .5f, .5f))), "Cropped PNG invalid.");
            int croppedRed = image.GetPixels32().Count(p => p.r > 100 && p.g < 30);
            Check(croppedRed > fullRed * 3, "Crop did not enlarge the subject within the output image.");
            Check(image.LoadImage(PhotoCapture.Render(source, new Rect(.65f, .25f, .3f, .5f))), "Off-centre crop invalid.");
            Check(image.GetPixels32().All(p => p.r < 10 && p.g < 10 && p.b < 10), "Off-centre crop included geometry outside its region.");
            Check(source.projectionMatrix == projectionBefore, "Capture changed the player's projection.");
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

    [MenuItem("Tools/BAS VR/Verify Photo Studio Lighting And Controls")]
    public static void VerifyLightingAndControls()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var original = SceneManager.GetActiveScene();
        var scratch = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scratch);
        PhotoStudioLighting lighting = null;
        PhotoDroneVisual visual = null;
        Texture2D image = null;
        try
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            RenderSettings.ambientIntensity = 0;
            lighting = new PhotoStudioLighting();
            var frame = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/NewParts/BottomPlate/R1_FrameBottomPlate.prefab"));
            var renderer = frame.GetComponentInChildren<MeshRenderer>();
            visual = PhotoDroneVisual.Create(new[] { renderer }, "test");
            var importedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            if (!importedMesh.isReadable)
                Check(visual.GetComponentInChildren<MeshFilter>(true).sharedMesh == importedMesh,
                    "GPU-only imported geometry must keep its shared asset mesh.");
            foreach (var mesh in visual.GetComponentsInChildren<MeshRenderer>(true)) mesh.gameObject.layer = LayerMask.NameToLayer("PhotoDrone");
            visual.transform.rotation = Quaternion.AngleAxis(-20f, Vector3.right);
            visual.gameObject.SetActive(true);
            frame.SetActive(false);
            var camera = new GameObject("Test XR camera", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.aspect = 1;
            camera.transform.position = new Vector3(0, 0, -1.7f);
            var lamp = new GameObject("Key light", typeof(Light)).GetComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 5;
            lamp.spotAngle = 65;
            lamp.intensity = 3;
            lamp.renderingLayerMask = 1;
            lamp.cullingMask = LayerMask.GetMask("PhotoDrone");
            lamp.transform.position = new Vector3(-.6f, .55f, -.6f);
            lamp.transform.LookAt(Vector3.zero);
            image = new Texture2D(2, 2);
            Check(image.LoadImage(PhotoCapture.Render(camera)), "Frame capture failed.");
            int visible = image.GetPixels32().Count(p => p.r > 5 || p.g > 5 || p.b > 5);
            Check(visible > 1000, $"Actual frame material is not readable from the starting view: pixels={visible}, bounds={visual.GetComponentInChildren<MeshRenderer>().bounds}, shader={renderer.sharedMaterial.shader.name}.");
            var corner = image.GetPixel(10, 10);
            Check(corner.r < .02f && corner.g < .02f && corner.b < .02f, "Studio fill changed the black photo background.");
            var workspace = new GameObject("Test studio");
            var view = workspace.AddComponent<PhotoStudioView>();
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            void Set(string name, object value) => typeof(PhotoStudioView).GetField(name, flags).SetValue(view, value);
            object Get(string name) => typeof(PhotoStudioView).GetField(name, flags).GetValue(view);
            void Call(string name, params object[] args) => typeof(PhotoStudioView).GetMethod(name, flags).Invoke(view, args);
            Set("playerCamera", camera);
            Set("handleMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/_GAME/Resources/Materials/PhotoHandle.mat"));
            var canvas = PhotoStudioUI.Canvas(workspace.transform, camera);
            Set("_canvas", canvas);
            Call("BuildUI");
            Set("_drone", visual);
            var captureFrame = (RectTransform)Get("_captureFrame");
            var cropRegion = PhotoCapture.ViewportBounds(camera, captureFrame);
            Check(cropRegion.width > 0 && cropRegion.height > 0 && cropRegion.height < .8f,
                "Menu bounds did not trim the surrounding camera space.");
            Call("SetGalleryVisible", true);
            Check(!visual.gameObject.activeSelf && !((UnityEngine.UI.Button)Get("_captureButton")).interactable,
                "Gallery did not hide the drone or block blank captures.");
            Call("SetGalleryVisible", false);
            Check(visual.gameObject.activeSelf, "Closing gallery did not restore the drone.");
            Call("AddLight");
            Set("_ready", true);
            Call("SetGalleryVisible", true);
            view.Apply(new PhotoStudioRequest { Action = PhotoStudioAction.Menu });
            Check(!visual.gameObject.activeSelf, "Photo menu must hide the drone after gallery.");
            Call("SetGalleryVisible", true);
            view.Apply(new PhotoStudioRequest { Action = PhotoStudioAction.CloseGallery });
            Check(!visual.gameObject.activeSelf, "Gallery Close must keep the drone hidden behind the menu.");
            view.Apply(new PhotoStudioRequest { Action = PhotoStudioAction.Menu });
            Check(visual.gameObject.activeSelf, "Closing menu did not restore the drone.");
            var lights = (System.Collections.Generic.List<Light>)Get("_lights");
            var source = lights.Single();
            var arrow = source.transform.Find("Light direction").GetComponent<LineRenderer>();
            Check(arrow.positionCount == 9 && arrow.gameObject.layer != LayerMask.NameToLayer("PhotoDrone"), "Light direction arrow is missing or captured in photos.");
            source.transform.rotation = Quaternion.Euler(30, 60, 10);
            var direction = arrow.transform.TransformDirection(arrow.GetPosition(1) - arrow.GetPosition(0)).normalized;
            Check(Vector3.Dot(direction, source.transform.forward) > .999f, "Arrow direction does not match light direction.");
            var rig = new GameObject("Tracking origin").transform;
            camera.transform.SetParent(rig, true);
            Set("_viewOrigin", rig);
            var cameraStart = camera.transform.position;
            var uiStart = canvas.position;
            var droneStart = visual.transform.position;
            var lightStart = source.transform.position;
            var offset = new Vector3(.3f, .2f, -.4f);
            Call("ApplyViewOffset", offset);
            Check(Vector3.Distance(camera.transform.position, cameraStart + offset) < .001f, "Three-axis view movement failed.");
            Check(Vector3.Distance(canvas.position, uiStart + offset) < .001f, "Controls did not follow view movement.");
            Check(visual.transform.position == droneStart && source.transform.position == lightStart, "View movement displaced drone or lights.");
            Call("ApplyViewOffset", Vector3.zero);
            Check(Vector3.Distance(camera.transform.position, cameraStart) < .001f, "View reset failed.");
            view.Apply(new PhotoStudioRequest { Action = PhotoStudioAction.ToggleLight });
            Check(!source.enabled && arrow.gameObject.activeInHierarchy, "Disabled light lost its direction marker.");
            view.Apply(new PhotoStudioRequest { Action = PhotoStudioAction.DeleteLight });
            Check(lights.Count == 0, "Light deletion failed after adding an arrow.");
            Debug.Log($"PASS Photo Studio: real frame lit ({visible} pixels), black background, XYZ view/reset, fixed drone/lights, arrow orientation/exclusion, disable/delete.");
        }
        finally
        {
            if (visual != null) Object.DestroyImmediate(visual.gameObject);
            if (image != null) Object.DestroyImmediate(image);
            lighting?.Dispose();
            SceneManager.SetActiveScene(original);
            EditorSceneManager.CloseScene(scratch, true);
        }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
#endif
