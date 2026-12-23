using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Zenject;

public sealed class PhotoStudioView : MonoBehaviour
{
    [SerializeField] private Camera playerCamera;
    [SerializeField] private InputActionReference menuAction;
    [SerializeField] private Material handleMaterial;
    private IEventBus _bus;
    private InputAction _fallbackMenu;
    private PhotoDroneVisual _drone;
    private RectTransform _canvas, _properties, _menu, _gallery;
    private TMP_Text _status, _lightLabel, _typeLabel, _galleryLabel, _enabledLabel;
    private Button _addLight;
    private Slider _red, _green, _blue, _intensity;
    private RawImage _galleryImage;
    private Texture2D _galleryTexture;
    private string[] _photos = Array.Empty<string>();
    private string _loadedPhoto;
    private int _photoIndex, _selected;
    private int _galleryLoad;
    private readonly List<Light> _lights = new();
    private readonly List<Button> _lightControls = new();
    private readonly List<GameObject> _lightMarkers = new();
    private readonly List<GameObject> _moveHandles = new(), _rotateHandles = new();
    private readonly List<Material> _materials = new();
    private GameObject _droneHandles;
    private bool _ready, _busy, _leaving;
    private string GalleryDirectory => Path.Combine(Application.persistentDataPath, "PhotoGallery");

    [Inject] public void Construct(IEventBus bus) => _bus = bus;

    private void OnEnable()
    {
        if (menuAction != null) menuAction.action.performed += OnMenu;
        else
        {
            _fallbackMenu = new InputAction("Photo menu", InputActionType.Button, "<XRController>{LeftHand}/menuButton");
#if UNITY_EDITOR
            _fallbackMenu.AddBinding("<Keyboard>/m");
#endif
            _fallbackMenu.performed += OnMenu;
            _fallbackMenu.Enable();
        }
    }
    private void OnMenu(InputAction.CallbackContext _) { if (_ready) Send(PhotoStudioAction.Menu); }
    private void OnDisable()
    {
        if (menuAction != null) menuAction.action.performed -= OnMenu;
        _fallbackMenu?.Dispose();
        _fallbackMenu = null;
    }

    private IEnumerator Start()
    {
        // The reused XR rig settles its entry pose before we place the workspace once.
        yield return new WaitForSecondsRealtime(1.1f);
        if (playerCamera == null) yield break;
        var forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
        transform.SetPositionAndRotation(playerCamera.transform.position + forward * 1.7f, Quaternion.LookRotation(forward));
        _canvas = PhotoStudioUI.Canvas(transform, playerCamera);
        _canvas.localPosition = new Vector3(0, 0, -.08f);
        BuildUI();
        _drone = PhotoDroneVisual.Take();
        if (_drone != null)
        {
            SceneManager.MoveGameObjectToScene(_drone.gameObject, gameObject.scene);
            _drone.transform.position = transform.position - Vector3.up * .05f;
            int layer = LayerMask.NameToLayer("PhotoDrone");
            if (layer < 0) { _status.text = "Не настроен слой PhotoDrone"; yield break; }
            foreach (var renderer in _drone.GetComponentsInChildren<MeshRenderer>(true)) renderer.gameObject.layer = layer;
            _drone.gameObject.SetActive(true);
            _droneHandles = CreateHandles(_drone.transform, true, .52f);
        }
        else _status.text = "Выберите дрон в сборке или ангаре";
        AddLight();
        _ready = true;
    }

    private void Send(PhotoStudioAction action, float value = 0) => _bus?.Publish(new PhotoStudioRequest { Action = action, Value = value });

    private void BuildUI()
    {
        _status = PhotoStudioUI.Label(_canvas, "Фотосессия", new Vector2(0, 350), new Vector2(650, 65), 28);
        PhotoStudioUI.Button(_canvas, "Вращать дрон", new Vector2(-220, -350), new Vector2(210, 58), () => Send(PhotoStudioAction.RotateDrone));
        PhotoStudioUI.Button(_canvas, "Снимок", new Vector2(0, -350), new Vector2(190, 58), () => Send(PhotoStudioAction.Capture));
        PhotoStudioUI.Button(_canvas, "Меню", new Vector2(210, -350), new Vector2(190, 58), () => Send(PhotoStudioAction.Menu));
        _properties = PhotoStudioUI.Panel(_canvas, "Light properties", new Vector2(340, 730), new Vector2(555, 0));
        PhotoStudioUI.Label(_properties, "СВОЙСТВА СВЕТА", new Vector2(0, 325), new Vector2(320, 45));
        _lightLabel = PhotoStudioUI.Label(_properties, "", new Vector2(0, 270), new Vector2(210, 40));
        _lightControls.Add(PhotoStudioUI.Button(_properties, "‹", new Vector2(-135, 270), new Vector2(45, 45), () => Send(PhotoStudioAction.SelectLight, -1)));
        _lightControls.Add(PhotoStudioUI.Button(_properties, "›", new Vector2(135, 270), new Vector2(45, 45), () => Send(PhotoStudioAction.SelectLight, 1)));
        _addLight = PhotoStudioUI.Button(_properties, "+ Добавить свет", new Vector2(0, 210), new Vector2(300, 48), () => Send(PhotoStudioAction.AddLight));
        var type = PhotoStudioUI.Button(_properties, "", new Vector2(0, 150), new Vector2(300, 48), () => Send(PhotoStudioAction.LightType));
        _lightControls.Add(type);
        _typeLabel = type.GetComponentInChildren<TMP_Text>();
        _lightControls.Add(PhotoStudioUI.Button(_properties, "Ручки перемещения", new Vector2(0, 90), new Vector2(300, 48), () => Send(PhotoStudioAction.MoveLight)));
        _lightControls.Add(PhotoStudioUI.Button(_properties, "Ручки вращения", new Vector2(0, 30), new Vector2(300, 48), () => Send(PhotoStudioAction.RotateLight)));
        _red = PhotoStudioUI.Slider(_properties, "Красный", -45, 1, v => Send(PhotoStudioAction.Red, v));
        _green = PhotoStudioUI.Slider(_properties, "Зелёный", -115, 1, v => Send(PhotoStudioAction.Green, v));
        _blue = PhotoStudioUI.Slider(_properties, "Синий", -185, 1, v => Send(PhotoStudioAction.Blue, v));
        _intensity = PhotoStudioUI.Slider(_properties, "Интенсивность", -255, 10, v => Send(PhotoStudioAction.Intensity, v));
        var enabledButton = PhotoStudioUI.Button(_properties, "", new Vector2(-78, -320), new Vector2(145, 52), () => Send(PhotoStudioAction.ToggleLight));
        _enabledLabel = enabledButton.GetComponentInChildren<TMP_Text>();
        _lightControls.Add(enabledButton);
        _lightControls.Add(PhotoStudioUI.Button(_properties, "Удалить", new Vector2(78, -320), new Vector2(145, 52), () => Send(PhotoStudioAction.DeleteLight)));

        _menu = PhotoStudioUI.Panel(_canvas, "Photo menu", new Vector2(420, 290), Vector2.zero);
        PhotoStudioUI.Label(_menu, "ФОТОСЕССИЯ", new Vector2(0, 100), new Vector2(380, 45), 28);
        PhotoStudioUI.Button(_menu, "Галерея", new Vector2(0, 40), new Vector2(350, 50), () => Send(PhotoStudioAction.Gallery));
        PhotoStudioUI.Button(_menu, "Вернуться к дрону", new Vector2(0, -25), new Vector2(350, 50), () => Send(PhotoStudioAction.Return));
        PhotoStudioUI.Button(_menu, "Продолжить", new Vector2(0, -90), new Vector2(350, 50), () => Send(PhotoStudioAction.Menu));
        _menu.gameObject.SetActive(false);

        _gallery = PhotoStudioUI.Panel(_canvas, "Photo gallery", new Vector2(900, 640), new Vector2(-90, 0));
        _galleryLabel = PhotoStudioUI.Label(_gallery, "Галерея", new Vector2(0, 275), new Vector2(820, 55), 24);
        var pictureObject = new GameObject("Photo", typeof(RectTransform), typeof(RawImage));
        var picture = (RectTransform)pictureObject.transform;
        picture.SetParent(_gallery, false);
        picture.sizeDelta = new Vector2(840, 440);
        picture.anchoredPosition = new Vector2(0, 10);
        _galleryImage = pictureObject.GetComponent<RawImage>();
        _galleryImage.color = Color.white;
        var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fit.aspectRatio = 16f / 9f;
        // Fit inside a dedicated viewport, leaving the gallery title and controls unobstructed.
        var viewport = new GameObject("Photo viewport", typeof(RectTransform));
        viewport.transform.SetParent(_gallery, false);
        ((RectTransform)viewport.transform).sizeDelta = new Vector2(840, 440);
        ((RectTransform)viewport.transform).anchoredPosition = new Vector2(0, 10);
        picture.SetParent(viewport.transform, false);
        picture.anchoredPosition = Vector2.zero;
        picture.gameObject.AddComponent<PhotoGallerySwipe>().Navigate = delta => Send(delta > 0 ? PhotoStudioAction.Next : PhotoStudioAction.Previous);
        PhotoStudioUI.Button(_gallery, "‹ Назад", new Vector2(-285, -265), new Vector2(190, 50), () => Send(PhotoStudioAction.Previous));
        PhotoStudioUI.Button(_gallery, "Закрыть", new Vector2(0, -265), new Vector2(190, 50), () => Send(PhotoStudioAction.CloseGallery));
        PhotoStudioUI.Button(_gallery, "Вперёд ›", new Vector2(285, -265), new Vector2(190, 50), () => Send(PhotoStudioAction.Next));
        _gallery.gameObject.SetActive(false);
    }

    public void Apply(PhotoStudioRequest request)
    {
        if (!_ready || _leaving) return;
        var action = request.Action;
        var light = _lights.Count > 0 ? _lights[_selected] : null;
        switch (action)
        {
            case PhotoStudioAction.RotateDrone:
                if (_droneHandles != null) _droneHandles.SetActive(!_droneHandles.activeSelf);
                break;
            case PhotoStudioAction.AddLight: AddLight(); break;
            case PhotoStudioAction.SelectLight:
                if (light == null) break;
                HideLightHandles();
                _selected = (_selected + (int)request.Value + _lights.Count) % _lights.Count;
                RefreshLight(); break;
            case PhotoStudioAction.MoveLight: ToggleLightHandles(_moveHandles); break;
            case PhotoStudioAction.RotateLight: ToggleLightHandles(_rotateHandles); break;
            case PhotoStudioAction.LightType:
                if (light == null) break;
                light.type = light.type == LightType.Spot ? LightType.Point : LightType.Spot;
                RefreshLight(); break;
            case PhotoStudioAction.Red: SetColor(light, 0, request.Value); break;
            case PhotoStudioAction.Green: SetColor(light, 1, request.Value); break;
            case PhotoStudioAction.Blue: SetColor(light, 2, request.Value); break;
            case PhotoStudioAction.Intensity:
                if (light != null) { light.intensity = Mathf.Clamp(request.Value, 0, 10); RefreshLight(); }
                break;
            case PhotoStudioAction.ToggleLight:
                if (light != null) { light.enabled = !light.enabled; RefreshLight(); }
                break;
            case PhotoStudioAction.DeleteLight: DeleteSelectedLight(); break;
            case PhotoStudioAction.Capture: Capture(); break;
            case PhotoStudioAction.Menu:
                HideLightHandles();
                if (_droneHandles != null) _droneHandles.SetActive(false);
                _gallery.gameObject.SetActive(false);
                _menu.gameObject.SetActive(!_menu.gameObject.activeSelf);
                break;
            case PhotoStudioAction.Gallery: OpenGallery(); break;
            case PhotoStudioAction.Previous: ShowPhoto(_photoIndex - 1); break;
            case PhotoStudioAction.Next: ShowPhoto(_photoIndex + 1); break;
            case PhotoStudioAction.CloseGallery: _gallery.gameObject.SetActive(false); _menu.gameObject.SetActive(true); break;
            case PhotoStudioAction.Return: Return(); break;
        }
    }

    private void AddLight()
    {
        if (_lights.Count >= 4) return;
        HideLightHandles();
        var go = new GameObject("Photo light " + (_lights.Count + 1));
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(-.6f + .35f * _lights.Count, .55f, -.6f);
        go.transform.rotation = Quaternion.LookRotation(transform.position - go.transform.position);
        var light = go.AddComponent<Light>();
        light.type = LightType.Spot;
        light.spotAngle = 65;
        light.innerSpotAngle = 35;
        light.intensity = 3;
        light.range = 5;
        light.shadows = LightShadows.None;
        light.cullingMask = LayerMask.GetMask("PhotoDrone");
        _lights.Add(light);
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "Light marker";
        marker.transform.SetParent(go.transform, false);
        marker.transform.localScale = Vector3.one * .045f;
        PhotoCapture.Release(marker.GetComponent<Collider>());
        marker.GetComponent<Renderer>().sharedMaterial = AxisMaterial(Color.yellow);
        _lightMarkers.Add(marker);
        _moveHandles.Add(CreateHandles(go.transform, false, .23f));
        _rotateHandles.Add(CreateHandles(go.transform, true, .25f));
        _selected = _lights.Count - 1;
        RefreshLight();
    }

    private static void SetColor(Light light, int channel, float value)
    {
        if (light == null) return;
        var color = light.color;
        color[channel] = Mathf.Clamp01(value);
        light.color = color;
    }
    private void RefreshLight()
    {
        bool hasLight = _lights.Count > 0;
        var light = hasLight ? _lights[_selected] : null;
        foreach (var control in _lightControls) control.interactable = hasLight;
        _red.interactable = _green.interactable = _blue.interactable = _intensity.interactable = hasLight;
        _lightLabel.text = hasLight ? $"Свет {_selected + 1} / {_lights.Count}" : "Нет источников";
        _typeLabel.text = !hasLight ? "Тип: —" : light.type == LightType.Spot ? "Тип: Спот" : "Тип: Вокруг";
        _enabledLabel.text = !hasLight ? "Включить" : light.enabled ? "Выключить" : "Включить";
        _red.SetValueWithoutNotify(hasLight ? light.color.r : 0);
        _green.SetValueWithoutNotify(hasLight ? light.color.g : 0);
        _blue.SetValueWithoutNotify(hasLight ? light.color.b : 0);
        _intensity.SetValueWithoutNotify(hasLight ? light.intensity : 0);
        _addLight.interactable = _lights.Count < 4;
    }

    private void DeleteSelectedLight()
    {
        if (_lights.Count == 0) return;
        HideLightHandles();
        var root = _lights[_selected].gameObject;
        root.SetActive(false);
        // Release this source's owned handle materials even after repeated add/delete cycles.
        var materials = new HashSet<Material>();
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            foreach (var material in renderer.sharedMaterials) materials.Add(material);
        _lights.RemoveAt(_selected);
        _lightMarkers.RemoveAt(_selected);
        _moveHandles.RemoveAt(_selected);
        _rotateHandles.RemoveAt(_selected);
        PhotoCapture.Release(root);
        foreach (var material in materials)
            if (_materials.Remove(material)) PhotoCapture.Release(material);
        _selected = Mathf.Clamp(_selected, 0, Mathf.Max(0, _lights.Count - 1));
        RefreshLight();
    }
    private void HideLightHandles()
    {
        foreach (var handles in _moveHandles) handles.SetActive(false);
        foreach (var handles in _rotateHandles) handles.SetActive(false);
    }
    private void ToggleLightHandles(List<GameObject> group)
    {
        if (group.Count == 0) return;
        bool show = !group[_selected].activeSelf;
        HideLightHandles();
        group[_selected].SetActive(show);
    }

    private Material AxisMaterial(Color color)
    {
        var material = new Material(handleMaterial);
        material.SetColor("_BaseColor", color);
        material.SetColor("_Color", color);
        _materials.Add(material);
        return material;
    }

    private GameObject CreateHandles(Transform target, bool rotate, float radius)
    {
        var root = new GameObject(rotate ? "Rotation handles" : "Move handles");
        // Keep handles a readable size even when the drone preview has been scaled down.
        root.transform.SetParent(target, false);
        root.transform.localScale = new Vector3(1f / target.lossyScale.x, 1f / target.lossyScale.y, 1f / target.lossyScale.z);
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
        Color[] colors = { new Color(1f, .22f, .18f), new Color(.2f, 1f, .35f), new Color(.2f, .55f, 1f) };
        for (int i = 0; i < 3; i++)
        {
            var material = AxisMaterial(colors[i]);
            var axis = axes[i];
            var tangent = axes[(i + 1) % 3];
            var bitangent = Vector3.Cross(axis, tangent);
            var ring = new GameObject("Axis " + i, typeof(LineRenderer));
            ring.transform.SetParent(root.transform, false);
            var line = ring.GetComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.widthMultiplier = .008f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.loop = rotate;
            line.positionCount = rotate ? 64 : 2;
            if (rotate)
                for (int n = 0; n < 64; n++)
                {
                    float angle = n * Mathf.PI * 2f / 64;
                    line.SetPosition(n, (tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle)) * radius);
                }
            else { line.SetPosition(0, Vector3.zero); line.SetPosition(1, axis * radius); }
            int knobs = rotate ? 4 : 1;
            for (int n = 0; n < knobs; n++)
            {
                float angle = n * Mathf.PI * .5f + .38f;
                var knob = GameObject.CreatePrimitive(rotate ? PrimitiveType.Sphere : PrimitiveType.Cube);
                knob.name = rotate ? "Rotate axis " + i : "Move axis " + i;
                knob.transform.SetParent(root.transform, false);
                knob.transform.localPosition = rotate ? (tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle)) * radius : axis * radius;
                knob.transform.localScale = Vector3.one * .055f;
                knob.GetComponent<Renderer>().sharedMaterial = material;
                knob.AddComponent<PhotoTransformHandle>().Configure(target, axis, rotate);
            }
        }
        root.SetActive(false);
        return root;
    }

    private async void Capture()
    {
        if (_busy || _drone == null) return;
        _busy = true;
        try
        {
            _status.text = "Сохраняю снимок…";
            var bytes = PhotoCapture.Render(playerCamera);
            Directory.CreateDirectory(GalleryDirectory);
            string path = Path.Combine(GalleryDirectory, DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N") + ".png");
            await System.Threading.Tasks.Task.Run(() =>
            {
                string temporary = path + ".tmp";
                try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, path); }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            });
            if (this != null) _status.text = "Снимок сохранён · Меню → Галерея";
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            if (this != null) _status.text = "Не удалось сохранить снимок";
        }
        finally { _busy = false; }
    }

    private void OpenGallery()
    {
        _menu.gameObject.SetActive(false);
        _gallery.gameObject.SetActive(true);
        try
        {
            _photos = Directory.Exists(GalleryDirectory) ? Directory.GetFiles(GalleryDirectory, "*.png") : Array.Empty<string>();
            Array.Sort(_photos, StringComparer.Ordinal);
            Array.Reverse(_photos);
            ShowPhoto(0);
        }
        catch (Exception exception) { Debug.LogException(exception); _galleryLabel.text = "Не удалось открыть галерею"; }
    }

    private async void ShowPhoto(int index)
    {
        int nextIndex = Mathf.Clamp(index, 0, Mathf.Max(0, _photos.Length - 1));
        if (_photos.Length > 0 && _galleryTexture != null && _loadedPhoto == _photos[nextIndex]) return;
        int load = ++_galleryLoad;
        if (_galleryTexture != null) Destroy(_galleryTexture);
        _galleryTexture = null;
        _loadedPhoto = null;
        _galleryImage.texture = null;
        if (_photos.Length == 0) { _galleryLabel.text = "Галерея пуста · Сделайте первый снимок"; return; }
        _photoIndex = nextIndex;
        try
        {
            string path = _photos[_photoIndex];
            var bytes = await System.Threading.Tasks.Task.Run(() => File.ReadAllBytes(path));
            if (this == null || load != _galleryLoad) return;
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            _galleryTexture = texture;
            if (!texture.LoadImage(bytes, true)) throw new IOException("Повреждённый снимок");
            _galleryImage.texture = texture;
            _loadedPhoto = path;
            _galleryImage.GetComponent<AspectRatioFitter>().aspectRatio = (float)texture.width / texture.height;
            _galleryLabel.text = $"Галерея · {_photoIndex + 1} / {_photos.Length} · Свайп для перелистывания";
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            if (this != null && load == _galleryLoad) _galleryLabel.text = "Не удалось открыть снимок · Листайте дальше";
        }
    }

    private async void Return()
    {
        if (_busy) return;
        _leaving = true;
        try { await new LoadingSceneTransition().LoadAsync(_drone != null ? _drone.ReturnScene : MenuNavigationService.ConstructorScenePath); }
        catch (Exception exception) { Debug.LogException(exception); if (this != null) { _leaving = false; _status.text = "Не удалось вернуться"; } }
    }

    private void OnDestroy()
    {
        ++_galleryLoad;
        if (_drone != null) Destroy(_drone.gameObject);
        if (_galleryTexture != null) Destroy(_galleryTexture);
        foreach (var material in _materials) PhotoCapture.Release(material);
    }
}
