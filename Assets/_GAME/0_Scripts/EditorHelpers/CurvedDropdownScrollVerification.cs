#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class CurvedDropdownScrollVerification
{
    [MenuItem("Tools/BAS VR/Verify/Curved dropdown scrolling")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit Mode only.");
        var scene = EditorSceneManager.NewPreviewScene();
        var texture = new RenderTexture(1024, 1024, 0);
        try
        {
            GameObject Create(string name)
            {
                var go = new GameObject(name);
                SceneManager.MoveGameObjectToScene(go, scene);
                return go;
            }
            var camera = Create("Canvas camera").AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 0, -10);
            camera.orthographic = true;
            camera.orthographicSize = 5;
            camera.targetTexture = texture;
            var inputCamera = Create("XR input camera").AddComponent<Camera>();
            inputCamera.transform.position = new Vector3(100, 100, -10);
            var canvas = Create("Canvas").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = Vector2.one * 10;
            canvas.gameObject.AddComponent<CurvedScreenRaycaster>();
            var es = Create("Event system").AddComponent<EventSystem>();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_GAME/Prefabs/UI/Curved Part Screen.prefab");
            foreach (var original in source.GetComponentsInChildren<CurvedScreenDropdown>(true))
            {
                var dropdown = UnityEngine.Object.Instantiate(original, canvas.transform, false);
                dropdown.gameObject.SetActive(true);
                var rect = (RectTransform)dropdown.transform;
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                rect.pivot = new Vector2(.5f, 1);
                rect.anchoredPosition = new Vector2(0, 2);
                rect.localScale = Vector3.one * .01f;
                rect.sizeDelta = new Vector2(400, 40);
                // TMP normally initializes its tween runner when entering Play Mode.
                var field = typeof(TMP_Dropdown).GetField("m_AlphaTweenRunner", BindingFlags.NonPublic | BindingFlags.Instance);
                var runner = Activator.CreateInstance(field.FieldType, true);
                runner.GetType().GetMethod("Init").Invoke(runner, new object[] { dropdown });
                field.SetValue(dropdown, runner);
                dropdown.alphaFadeSpeed = 0;
                foreach (int count in new[] { 1, 3, 21 })
                {
                    dropdown.ClearOptions();
                    dropdown.AddOptions(Enumerable.Range(0, count).Select(i => "Material " + i).ToList());
                    dropdown.SetValueWithoutNotify(0);
                    dropdown.Show();
                    var popup = dropdown.transform.Find("Dropdown List");
                    Check(popup != null, "Popup did not open.");
                    var scroll = popup.GetComponent<ScrollRect>();
                    var bar = scroll.verticalScrollbar;
                    Check(scroll is CurvedScreenScrollRect && bar is CurvedScreenScrollbar, "Unmigrated dropdown controls.");
                    Check(!scroll.inertia && scroll.movementType == ScrollRect.MovementType.Clamped, "Unbounded scrolling.");
                    Check(scroll.viewport.GetComponent<RectMask2D>() != null && scroll.viewport.GetComponent<Mask>() == null,
                        "Dropdown clipping depends on an unavailable stencil buffer.");
                    var raycaster = popup.GetComponent<CurvedScreenRaycaster>();
                    Check(raycaster != null, "Popup raycaster missing.");
                    typeof(CurvedScreenRaycaster).GetField("inputCamera", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(raycaster, inputCamera);
                    Canvas.ForceUpdateCanvases();
                    scroll.Rebuild(CanvasUpdate.PostLayout);
                    if (count < 4)
                    {
                        Check(scroll.content.rect.height <= scroll.viewport.rect.height + .1f, "Short list grew outside viewport.");
                        dropdown.Hide();
                        continue;
                    }
                    scroll.verticalNormalizedPosition = .8f;
                    scroll.Rebuild(CanvasUpdate.PostLayout);
                    var pointer = new PointerEventData(es) { button = PointerEventData.InputButton.Left };
                    pointer.pointerPressRaycast = new RaycastResult { module = raycaster, gameObject = bar.gameObject };
                    pointer.pointerCurrentRaycast = pointer.pointerPressRaycast;
                    var area = (RectTransform)bar.handleRect.parent;
                    Vector2 Pixel(Vector3 point) => camera.WorldToScreenPoint(point);
                    Vector2 HandlePoint(float value) => Pixel(area.TransformPoint(new Vector3(area.rect.center.x,
                        area.rect.yMin + area.rect.height * (bar.size * .5f + value * (1 - bar.size)) + 3)));
                    // Grab away from the handle center: pointer-down must preserve the offset.
                    pointer.position = HandlePoint(.8f);
                    pointer.pressPosition = pointer.position;
                    var press = pointer.pointerPressRaycast;
                    press.screenPosition = pointer.position;
                    pointer.pointerPressRaycast = pointer.pointerCurrentRaycast = press;
                    bar.OnPointerDown(pointer);
                    Check(Mathf.Abs(scroll.verticalNormalizedPosition - .8f) < .02f, "Scrollbar jumped on press: list=" + scroll.verticalNormalizedPosition + ", bar=" + bar.value + ", size=" + bar.size + ", area=" + area.rect + ", handle=" + bar.handleRect.rect);
                    bar.OnBeginDrag(pointer);
                    foreach (float target in new[] { .2f, .8f, .45f, 0, 1 })
                    {
                        pointer.position = HandlePoint(target);
                        bar.OnDrag(pointer);
                        Check(Mathf.Abs(scroll.verticalNormalizedPosition - target) < .02f, "Scrollbar drag mismatch: " + scroll.verticalNormalizedPosition + " expected " + target);
                        Check(raycaster.eventCamera == inputCamera, "Control changed the raycast sorting camera.");
                    }
                    bar.OnPointerUp(pointer);
                    // Clicking the track jumps to the pointer once and cannot start repeat scrolling.
                    pointer.position = HandlePoint(.25f);
                    pointer.pressPosition = pointer.position;
                    press.screenPosition = pointer.position;
                    pointer.pointerPressRaycast = pointer.pointerCurrentRaycast = press;
                    bar.OnPointerDown(pointer);
                    Check(Mathf.Abs(scroll.verticalNormalizedPosition - .25f) < .04f, "Scrollbar track click failed.");
                    bar.OnPointerUp(pointer);
                    scroll.verticalNormalizedPosition = 1;
                    scroll.Rebuild(CanvasUpdate.PostLayout);
                    pointer.pointerPressRaycast = new RaycastResult { module = raycaster, gameObject = scroll.viewport.gameObject };
                    pointer.position = Pixel(scroll.viewport.TransformPoint(scroll.viewport.rect.center));
                    var start = pointer.position;
                    scroll.OnInitializePotentialDrag(pointer);
                    scroll.OnBeginDrag(pointer);
                    scroll.OnDrag(pointer);
                    Check(Mathf.Abs(scroll.verticalNormalizedPosition - 1) < .001f, "List moved without a pointer delta.");
                    pointer.position = start + Vector2.up * 50;
                    scroll.OnDrag(pointer);
                    Check(scroll.verticalNormalizedPosition < .95f && scroll.verticalNormalizedPosition >= 0, "List drag direction is wrong.");
                    pointer.position = start + Vector2.up * 5000;
                    scroll.OnDrag(pointer);
                    Check(Mathf.Abs(scroll.verticalNormalizedPosition) < .001f, "Bottom boundary failed.");
                    pointer.position = start - Vector2.up * 5000;
                    scroll.OnDrag(pointer);
                    Check(Mathf.Abs(scroll.verticalNormalizedPosition - 1) < .001f, "Top boundary failed.");
                    scroll.OnEndDrag(pointer);
                    Check(scroll.velocity == Vector2.zero, "List retained inertia.");
                    Check(raycaster.eventCamera == inputCamera, "Scroll left the control camera active.");
                    dropdown.Hide();
                }
                UnityEngine.Object.DestroyImmediate(dropdown.gameObject);
            }
            Debug.Log("PASS: material/preset lists with 1, 3, 21 options; off-center scrollbar grab, track click, both drag directions, clamped boundaries, no inertia, XR sorting camera preserved.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
