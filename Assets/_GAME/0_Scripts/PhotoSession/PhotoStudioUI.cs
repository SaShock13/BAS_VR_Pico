using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public static class PhotoStudioUI
{
    public static RectTransform Panel(Transform parent, string name, Vector2 size, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        go.GetComponent<Image>().color = new Color(.035f, .05f, .075f, .97f);
        return rect;
    }

    public static RectTransform Canvas(Transform parent, Camera camera)
    {
        var go = new GameObject("Photo studio UI", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(1500, 1000);
        rect.localScale = Vector3.one * .0014f;
        return rect;
    }

    public static TMP_Text Label(Transform parent, string text, Vector2 position, Vector2 size, float fontSize = 25)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TextMeshProUGUI>();
        label.rectTransform.sizeDelta = size;
        label.rectTransform.anchoredPosition = position;
        LocalizedGameText.Set(label, text);
        label.fontSize = fontSize;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    public static Button Button(Transform parent, string text, Vector2 position, Vector2 size, UnityAction click)
    {
        var rect = Panel(parent, text, size, position);
        rect.GetComponent<Image>().color = new Color(.1f, .19f, .27f);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(click);
        Label(rect, text, Vector2.zero, size - new Vector2(10, 4), 23);
        return button;
    }

    public static Slider Slider(Transform parent, string text, float y, float max, UnityAction<float> change)
    {
        Label(parent, text, new Vector2(-85, y + 23), new Vector2(150, 30), 20);
        var rect = Panel(parent, text, new Vector2(285, 16), new Vector2(0, y));
        var slider = rect.gameObject.AddComponent<Slider>();
        var handle = Panel(rect, "Handle", new Vector2(24, 32), Vector2.zero);
        handle.GetComponent<Image>().color = new Color(.3f, .8f, 1f);
        slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.minValue = 0;
        slider.maxValue = max;
        slider.onValueChanged.AddListener(change);
        return slider;
    }
}
