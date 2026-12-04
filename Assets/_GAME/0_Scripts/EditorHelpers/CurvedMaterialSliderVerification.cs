#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CurvedMaterialSliderVerification
{
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit Mode only.");
        var panel = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<PartPanelUI>(true)).First();
        var binding = new SerializedObject(panel);
        var scene = EditorSceneManager.NewPreviewScene();
        var texture = new RenderTexture(1024, 1024, 0);
        using var bus = new EventBus(new Logger(), new Zenject.DiContainer()); bus.Initialize();
        try
        {
            var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(D6BodyCustomizationSetup.BodyPath), scene);
            var view = body.GetComponent<DronePartView>(); if (view == null) view = body.AddComponent<DronePartView>();
            view.Init("material-check", bus, false);
            GameObject Create(string name) { var go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, scene); return go; }
            var camera = Create("CanvasCamera").AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 0, -10); camera.orthographic = true; camera.orthographicSize = 5; camera.targetTexture = texture;
            var inputCamera = Create("XRCamera").AddComponent<Camera>(); inputCamera.transform.position = new Vector3(100, 100, -10);
            var canvas = Create("Canvas").AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = Vector2.one * 10;
            var raycaster = canvas.gameObject.AddComponent<CurvedScreenRaycaster>();
            typeof(CurvedScreenRaycaster).GetField("inputCamera", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(raycaster, inputCamera);
            foreach (var name in new[] { "_smoothnessSlider", "_metalnessSlider" })
            {
                var source = (Slider)binding.FindProperty(name).objectReferenceValue;
                if (!(source is CurvedScreenSlider)) throw new Exception("Slider migration missing: " + name);
                var clone = UnityEngine.Object.Instantiate(source.gameObject, canvas.transform, false);
                var slider = clone.GetComponent<Slider>(); clone.SetActive(true); slider.interactable = true;
                slider.onValueChanged.RemoveAllListeners();
                if (name == "_smoothnessSlider") slider.onValueChanged.AddListener(view.ApplyPreviewSmoothness);
                else slider.onValueChanged.AddListener(view.ApplyPreviewMetallness);
                var rect = (RectTransform)clone.transform; rect.localPosition = Vector3.zero; rect.localScale = Vector3.one * .01f; rect.sizeDelta = new Vector2(800, 100);
                Canvas.ForceUpdateCanvases();
                var area = (RectTransform)slider.handleRect.parent;
                Vector2 Pixel(float value) => camera.WorldToScreenPoint(area.TransformPoint(new Vector3(Mathf.Lerp(area.rect.xMin, area.rect.xMax, value), area.rect.center.y)));
                var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left, position = Pixel(.2f) };
                pointer.pointerPressRaycast = new RaycastResult { module = raycaster, gameObject = clone, screenPosition = pointer.position };
                pointer.pointerCurrentRaycast = pointer.pointerPressRaycast;
                slider.OnPointerDown(pointer);
                foreach (float target in new[] { .2f, .8f, .45f })
                {
                    pointer.position = Pixel(target); slider.OnDrag(pointer);
                    if (Mathf.Abs(slider.normalizedValue - target) > .015f) throw new Exception(name + " drag mismatch: " + slider.normalizedValue + " expected " + target);
                    foreach (var renderer in body.GetComponentsInChildren<Renderer>(true))
                    {
                        var block = new MaterialPropertyBlock(); renderer.GetPropertyBlock(block);
                        var id = name == "_smoothnessSlider" ? ShaderIds.Smoothness : ShaderIds.Metallic;
                        if (Mathf.Abs(block.GetFloat(id) - target) > .015f) throw new Exception("Slider value did not reach renderer: " + name);
                    }
                }
                if (raycaster.eventCamera != inputCamera) throw new Exception("Slider changed raycast sorting camera.");
                slider.OnPointerUp(pointer);
                UnityEngine.Object.DestroyImmediate(clone);
            }
            Debug.Log("PASS: both material sliders track RenderTexture coordinates at 20%, 80%, 45%; XR sorting camera preserved.");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); UnityEngine.Object.DestroyImmediate(texture); }
    }

    private sealed class Logger : IAppLogger
    {
        public bool IsDebugEnabled => false;
        public void Initialize() { }
        public void Log(string message) { }
        public void LogWarning(string message) { }
        public void LogError(string message) { }
    }
}
#endif

