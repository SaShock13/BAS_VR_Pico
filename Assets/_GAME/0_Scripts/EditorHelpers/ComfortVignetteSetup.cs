#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.XR.CoreUtils;
using Object = UnityEngine.Object;

public static class ComfortVignetteSetup
{
    private const string Folder = "Assets/_GAME/Art/Comfort";
    // FlightSceneBootsttrap already excludes this presentation layer from drone / FPV cameras.
    private const int PlayerOnlyPresentationLayer = 31;

    [MenuItem("Tools/BAS VR/Comfort/Set Up Vignette")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var material = CreateAssets();
        foreach (var path in new[] { "Assets/Scenes/BootMenu.unity", MenuNavigationService.ConstructorScenePath,
            "Assets/Scenes/FlightScenes/FlightCoreScene.unity" })
        {
            var scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var rig in root.GetComponentsInChildren<XROrigin>(true)) BindRig(rig, material);
                    foreach (var page in root.GetComponentsInChildren<ComfortSettingsPageView>(true)) BuildPage(page);
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save " + path);
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Comfort vignette configured in BootMenu, constructor and flight scenes.");
    }

    private static Material CreateAssets()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_GAME/Art", "Comfort");
        string path = Folder + "/ComfortVignette.png";
        if (!File.Exists(path))
        {
            const int size = 512;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x, y) * (2f / (size - 1)) - Vector2.one;
                float a = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.9f, 1, p.magnitude));
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
        }
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = false;
        importer.isReadable = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        string materialPath = Folder + "/ComfortVignette.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (!material)
        {
            material = new Material(Shader.Find("BAS VR/Comfort Vignette"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        material.SetFloat("_Coverage", .1f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void BindRig(XROrigin rig, Material material)
    {
        if (!rig.Camera || !rig.GetComponent<ComfortLocomotionView>()) return;
        var view = rig.GetComponent<ComfortVignetteView>();
        rig.Camera.cullingMask |= 1 << PlayerOnlyPresentationLayer;
        if (view)
        {
            var existing = new SerializedObject(view);
            var existingCanvas = (Canvas)existing.FindProperty("canvas").objectReferenceValue;
            foreach (var child in existingCanvas.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PlayerOnlyPresentationLayer;
            return;
        }
        var root = new GameObject("Comfort Vignette", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        root.layer = PlayerOnlyPresentationLayer;
        root.transform.SetParent(rig.Camera.transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = rig.Camera;
        canvas.sortingOrder = 32000;
        canvas.enabled = false;
        var opacity = root.GetComponent<CanvasGroup>();
        opacity.alpha = 0;
        opacity.interactable = opacity.blocksRaycasts = false;
        var image = new GameObject("Radial Gradient", typeof(RectTransform), typeof(ComfortVignetteImage)).GetComponent<ComfortVignetteImage>();
        image.gameObject.layer = root.layer;
        image.transform.SetParent(root.transform, false);
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.sizeDelta = Vector2.zero;
        image.texture = material.mainTexture;
        image.material = material;
        image.raycastTarget = false;
        view = rig.gameObject.AddComponent<ComfortVignetteView>();
        var data = new SerializedObject(view);
        Bind(data, "rig", rig.Origin.transform);
        Bind(data, "head", rig.Camera);
        Bind(data, "canvas", canvas);
        Bind(data, "opacity", opacity);
        Bind(data, "image", image);
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildPage(ComfortSettingsPageView page)
    {
        var data = new SerializedObject(page);
        if (data.FindProperty("vignette").objectReferenceValue)
        {
            var existingFade = (Slider)data.FindProperty("vignetteFadeTime").objectReferenceValue;
            existingFade.minValue = .5f; existingFade.maxValue = 10; existingFade.SetValueWithoutNotify(2);
            ((TMP_Text)data.FindProperty("vignetteFadeLabel").objectReferenceValue).text = "Скорость появления: 2,0×\nВремя: 0,5 с";
            return;
        }
        var template = (Button)data.FindProperty("movement").objectReferenceValue;
        foreach (string field in new[] { "movement", "turning" })
        {
            var button = (Button)data.FindProperty(field).objectReferenceValue;
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(-185, rect.anchoredPosition.y);
            rect.sizeDelta = new Vector2(345, 50);
            button.GetComponentInChildren<TMP_Text>(true).fontSize = 22;
        }
        foreach (string field in new[] { "walkSpeed", "turnSpeed", "snapAngle" })
            Narrow((Slider)data.FindProperty(field).objectReferenceValue, -185);

        var oldToggle = page.transform.Find("VignetteEnabled");
        if (oldToggle) Object.DestroyImmediate(oldToggle.gameObject);
        var toggleObject = new GameObject("VignetteEnabled", typeof(RectTransform), typeof(Image), typeof(Toggle));
        toggleObject.transform.SetParent(page.transform, false);
        var background = toggleObject.GetComponent<Image>();
        var source = template.GetComponent<Image>();
        background.sprite = source.sprite;
        background.type = source.type;
        background.color = source.color;
        var toggle = toggleObject.GetComponent<Toggle>();
        var rectToggle = (RectTransform)toggle.transform;
        rectToggle.anchoredPosition = new Vector2(185, 125);
        rectToggle.sizeDelta = new Vector2(345, 50);
        toggle.targetGraphic = toggle.GetComponent<Image>();
        var label = Object.Instantiate(template.GetComponentInChildren<TMP_Text>(true), toggle.transform, false);
        label.text = "Включить виньетку";
        label.fontSize = 22;
        label.raycastTarget = false;
        var labelRect = (RectTransform)label.transform;
        labelRect.offsetMin = new Vector2(40, 0);
        labelRect.offsetMax = Vector2.zero;
        var box = new GameObject("Checkbox", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        box.transform.SetParent(toggle.transform, false);
        box.rectTransform.anchoredPosition = new Vector2(-145, 0);
        box.rectTransform.sizeDelta = new Vector2(28, 28);
        box.color = new Color(.15f, .18f, .2f, 1);
        box.raycastTarget = false;
        var check = Object.Instantiate(label, box.transform, false);
        check.name = "Checkmark";
        check.text = "✓";
        check.alignment = TextAlignmentOptions.Center;
        check.color = new Color(.94f, .65f, .2f, 1);
        var checkRect = (RectTransform)check.transform;
        checkRect.anchorMin = Vector2.zero; checkRect.anchorMax = Vector2.one;
        checkRect.offsetMin = checkRect.offsetMax = Vector2.zero;
        toggle.graphic = check;
        toggle.isOn = true;
        toggle.navigation = new Navigation { mode = Navigation.Mode.None };

        var fade = ComfortSettingsSetup.Slider(template.gameObject, page.transform, "VignetteFadeTime", 35, .5f, 10, false, out var fadeLabel);
        var strength = ComfortSettingsSetup.Slider(template.gameObject, page.transform, "VignetteStrength", -65, 0, 1, false, out var strengthLabel);
        fade.SetValueWithoutNotify(2);
        fadeLabel.text = "Скорость появления: 2,0×\nВремя: 0,5 с";
        strengthLabel.text = "Сила виньетки: 10%";
        Narrow(fade, 185); Narrow(strength, 185);
        Bind(data, "vignette", toggle);
        Bind(data, "vignetteFadeTime", fade);
        Bind(data, "vignetteStrength", strength);
        Bind(data, "vignetteFadeLabel", fadeLabel);
        Bind(data, "vignetteStrengthLabel", strengthLabel);
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void Narrow(Slider slider, float x)
    {
        var row = (RectTransform)slider.transform.parent;
        row.anchoredPosition = new Vector2(x, row.anchoredPosition.y);
        row.sizeDelta = new Vector2(345, 80);
        var label = row.GetComponentInChildren<TMP_Text>(true);
        label.fontSize = 21;
        ((RectTransform)label.transform).sizeDelta = new Vector2(345, 48);
        slider.GetComponent<RectTransform>().sizeDelta = new Vector2(300, 36);
        ((RectTransform)slider.transform.Find("Track")).sizeDelta = new Vector2(300, 36);
    }

    private static void Bind(SerializedObject data, string field, Object value) => data.FindProperty(field).objectReferenceValue = value;
}
#endif
