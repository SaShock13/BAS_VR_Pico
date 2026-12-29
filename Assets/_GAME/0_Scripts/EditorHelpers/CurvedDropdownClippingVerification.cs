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

public static class CurvedDropdownClippingVerification
{
    [MenuItem("Tools/BAS VR/Verify/Curved dropdown clipping without stencil")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Edit Mode only.");
        var scene = EditorSceneManager.NewPreviewScene();
        // Match the panel's depth-only texture: no stencil attachment to hide a broken mask.
        var target = new RenderTexture(1024, 1024, 16);
        var pixels = new Texture2D(1024, 1024, TextureFormat.RGBA32, false);
        var previousTarget = RenderTexture.active;
        try
        {
            GameObject Create(string name)
            {
                var go = new GameObject(name);
                SceneManager.MoveGameObjectToScene(go, scene);
                return go;
            }
            var camera = Create("Clipping camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.scene = scene;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.orthographic = true;
            camera.orthographicSize = 5;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.targetTexture = target;
            var canvas = Create("Canvas").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = Vector2.one * 10;
            canvas.gameObject.AddComponent<CurvedScreenRaycaster>();
            Create("Event system").AddComponent<EventSystem>();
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
                var field = typeof(TMP_Dropdown).GetField("m_AlphaTweenRunner", BindingFlags.NonPublic | BindingFlags.Instance);
                var runner = Activator.CreateInstance(field.FieldType, true);
                runner.GetType().GetMethod("Init").Invoke(runner, new object[] { dropdown });
                field.SetValue(dropdown, runner);
                dropdown.alphaFadeSpeed = 0;
                dropdown.ClearOptions();
                dropdown.AddOptions(Enumerable.Range(0, 21).Select(i => "Material " + i).ToList());
                dropdown.Show();
                var scroll = dropdown.transform.Find("Dropdown List").GetComponent<ScrollRect>();
                // Edit Mode does not advance TMP's fade coroutine.
                scroll.GetComponent<CanvasGroup>().alpha = 1;
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = .5f;
                scroll.Rebuild(CanvasUpdate.PostLayout);
                foreach (var toggle in scroll.content.GetComponentsInChildren<Toggle>())
                    toggle.transition = Selectable.Transition.None;
                // Give item backgrounds an unmistakable test color; retain the real viewport mask.
                foreach (var graphic in dropdown.GetComponentsInChildren<Graphic>())
                {
                    if (graphic.transform.IsChildOf(scroll.content) && graphic.name == "Item Background")
                    {
                        var image = (Image)graphic;
                        image.sprite = null;
                        image.color = Color.magenta;
                        image.canvasRenderer.SetColor(Color.white);
                    }
                    else if (graphic.transform != scroll.viewport) graphic.enabled = false;
                }
                var backgrounds = scroll.content.GetComponentsInChildren<Image>()
                    .Where(g => g.name == "Item Background").ToArray();
                Vector3 Center(Image image) => image.rectTransform.TransformPoint(image.rectTransform.rect.center);
                float Y(Image image) => scroll.viewport.InverseTransformPoint(Center(image)).y;
                var above = backgrounds.First(g => Y(g) > scroll.viewport.rect.yMax + 5);
                var below = backgrounds.First(g => Y(g) < scroll.viewport.rect.yMin - 5);
                var inside = backgrounds.OrderBy(g => Mathf.Abs(Y(g) - scroll.viewport.rect.center.y)).First();
                void Render()
                {
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0);
                    pixels.Apply();
                }
                bool Rendered(Image image)
                {
                    var point = camera.WorldToScreenPoint(Center(image));
                    if (point.x < 0 || point.x >= 1024 || point.y < 0 || point.y >= 1024)
                        throw new Exception("Clipping test sample fell outside the render target.");
                    var color = pixels.GetPixel((int)point.x, (int)point.y);
                    return color.r > .4f && color.b > .4f && color.g < .2f;
                }
                var clip = scroll.viewport.GetComponent<RectMask2D>();
                if (!clip) throw new Exception("Viewport has no stencil-independent mask.");
                // Negative control: these same outside samples must render with clipping off.
                clip.enabled = false;
                Render();
                if (!Rendered(above) || !Rendered(below)) throw new Exception("Clipping fixture did not expose both overflow regions.");
                clip.enabled = true;
                Render();
                if (!Rendered(inside)) throw new Exception("Visible item did not render: " + dropdown.name);
                if (Rendered(above) || Rendered(below)) throw new Exception("Dropdown items render outside viewport: " + dropdown.name);
                foreach (var hidden in new[] { above, below })
                    if (hidden.Raycast(camera.WorldToScreenPoint(Center(hidden)), camera))
                        throw new Exception("Clipped item still accepts raycasts: " + dropdown.name);
                dropdown.Hide();
                UnityEngine.Object.DestroyImmediate(dropdown.gameObject);
            }
            Debug.Log("PASS: material/preset items render inside the viewport, disappear above/below it, and reject outside raycasts on a texture without stencil.");
        }
        finally
        {
            RenderTexture.active = previousTarget;
            EditorSceneManager.ClosePreviewScene(scene);
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }
}
#endif
