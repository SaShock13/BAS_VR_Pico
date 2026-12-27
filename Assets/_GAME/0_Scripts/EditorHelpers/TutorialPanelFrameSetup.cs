#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class TutorialPanelFrameSetup
{
    private const string DronePath = "Assets/_GAME/Prefabs/UI/Curved Drone Screen Alyx.prefab";
    private const string TutorialPath = "Assets/_GAME/Prefabs/UI/TutorialMissionPanel.prefab";
    private static readonly string[] FrameNames =
        { "Screen Background", "Gold top strip", "Bottom rule", "Right edge", "Bottom corner", "Header divider" };

    [MenuItem("Tools/BAS VR/UI/Match drone and tutorial frame")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var drone = PrefabUtility.LoadPrefabContents(DronePath);
        var tutorial = PrefabUtility.LoadPrefabContents(TutorialPath);
        try
        {
            Canvas.ForceUpdateCanvases();
            var images = drone.GetComponentsInChildren<Image>(true);
            var top = images.Single(i => i.name == "Gold top strip");
            var side = images.Single(i => i.name == "Right edge");
            float outerRight = side.rectTransform.anchoredPosition.x + side.rectTransform.rect.xMax;
            float thickness = top.rectTransform.rect.height;
            side.rectTransform.sizeDelta = new Vector2(thickness, side.rectTransform.sizeDelta.y);
            side.rectTransform.anchoredPosition = new Vector2(outerRight - thickness * .5f, side.rectTransform.anchoredPosition.y);
            var canvas = (RectTransform)top.canvas.transform;
            var referenceSize = ReferenceSize(canvas);
            var surface = drone.transform.Find("Surface").GetComponent<MeshFilter>().sharedMesh;
            var vertices = surface.vertices;
            var uv = surface.uv;
            var mapping = Enumerable.Range(0, vertices.Length).GroupBy(i => uv[i].x)
                .OrderBy(g => g.Key).Select(g => new Vector2(g.Key,
                    (vertices[g.First()].x - surface.bounds.center.x) / surface.bounds.size.x)).ToArray();
            Rect MapBounds(Rect bounds)
            {
                float Map(float x)
                {
                    float u = x + .5f;
                    int i = 1;
                    while (i < mapping.Length - 1 && mapping[i].x < u) i++;
                    return Mathf.Lerp(mapping[i - 1].y, mapping[i].y,
                        Mathf.InverseLerp(mapping[i - 1].x, mapping[i].x, u));
                }
                return Rect.MinMaxRect(Map(bounds.xMin), bounds.yMin, Map(bounds.xMax), bounds.yMax);
            }
            var bands = FrameNames.Select(name =>
            {
                var image = images.Single(i => i.name == name);
                return new AlyxPanelGraphic.FrameBand { Bounds = MapBounds(NormalizedBounds(image.rectTransform, canvas)), Tint = image.color };
            }).ToArray();
            var view = tutorial.GetComponent<TutorialMissionPanel>();
            var binding = new SerializedObject(view);
            var panel = (RectTransform)binding.FindProperty("panel").objectReferenceValue;
            var body = ((TMP_Text)binding.FindProperty("body").objectReferenceValue).rectTransform;
            body.sizeDelta = new Vector2(1100, body.sizeDelta.y);
            panel.GetComponent<AlyxPanelGraphic>().SetReferenceFrame(new[] { bands[0] });
            var trim = panel.Find("Reference frame trim") as RectTransform;
            if (trim == null)
            {
                trim = new GameObject("Reference frame trim", typeof(RectTransform)).GetComponent<RectTransform>();
                trim.SetParent(panel, false);
            }
            trim.anchorMin = Vector2.zero; trim.anchorMax = Vector2.one;
            trim.pivot = new Vector2(.5f, .5f);
            trim.anchoredPosition = Vector2.zero; trim.sizeDelta = Vector2.zero;
            trim.gameObject.layer = panel.gameObject.layer;
            var frame = trim.GetComponent<AlyxPanelGraphic>() ?? trim.gameObject.AddComponent<AlyxPanelGraphic>();
            frame.SetReferenceFrame(bands.Skip(1).ToArray());
            frame.raycastTarget = false;
            if (trim.GetComponent<CurvedPanelMeshEffect>() == null) trim.gameObject.AddComponent<CurvedPanelMeshEffect>();
            // The reference screen draws its trim after its controls as well.
            // Keep the frame continuous even beside a full-width button.
            trim.SetAsLastSibling();

            // Share the reference header's vertical position and typography.
            // The step counter occupies the right side of the same header row.
            var header = drone.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Drone header");
            var title = (TMP_Text)binding.FindProperty("title").objectReferenceValue;
            var progress = (TMP_Text)binding.FindProperty("progress").objectReferenceValue;
            var headerBounds = MapBounds(NormalizedBounds(header.rectTransform, canvas));
            float left = headerBounds.xMin * panel.rect.width;
            float right = headerBounds.xMax * panel.rect.width;
            float height = headerBounds.height * panel.rect.height;
            float y = headerBounds.center.y * panel.rect.height;
            const float counterWidth = 300, gap = 20;
            float titleWidth = right - left - counterWidth - gap;
            Layout(title.rectTransform, new Vector2(left + titleWidth * .5f, y), new Vector2(titleWidth, height));
            title.font = header.font;
            title.fontSize = header.fontSize * panel.rect.height / referenceSize.y;
            title.fontStyle = header.fontStyle | FontStyles.UpperCase;
            title.color = header.color;
            title.alignment = header.alignment;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Layout(progress.rectTransform, new Vector2(right - counterWidth * .5f, y), new Vector2(counterWidth, height));
            progress.alignment = TextAlignmentOptions.Right;
            progress.textWrappingMode = TextWrappingModes.NoWrap;
            progress.fontSize = 26;
            progress.color = header.color;

            PrefabUtility.SaveAsPrefabAsset(drone, DronePath);
            PrefabUtility.SaveAsPrefabAsset(tutorial, TutorialPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(tutorial);
            PrefabUtility.UnloadPrefabContents(drone);
        }
        AssetDatabase.SaveAssets();
    }

    private static Rect NormalizedBounds(RectTransform item, RectTransform canvas)
    {
        // Screen-space camera canvases have no driven size while editing prefab
        // contents. Resolve their direct children's anchors against the capture RT.
        if (item.parent != canvas || Quaternion.Angle(item.localRotation, Quaternion.identity) > .01f)
            throw new InvalidOperationException("Reference frame must be a direct, unrotated canvas child.");
        var size = ReferenceSize(canvas);
        var childSize = Vector2.Scale(size, item.anchorMax - item.anchorMin) + item.sizeDelta;
        var anchor = item.anchorMin + Vector2.Scale(item.anchorMax - item.anchorMin, item.pivot);
        var center = item.anchoredPosition + Vector2.Scale(anchor - Vector2.one * .5f, size);
        Vector2 localScale = item.localScale;
        var min = center - Vector2.Scale(Vector2.Scale(childSize, item.pivot), localScale);
        var max = center + Vector2.Scale(Vector2.Scale(childSize, Vector2.one - item.pivot), localScale);
        return Rect.MinMaxRect(min.x / size.x, min.y / size.y, max.x / size.x, max.y / size.y);
    }

    private static Vector2 ReferenceSize(RectTransform canvas)
    {
        var camera = canvas.GetComponent<Canvas>().worldCamera;
        if (camera != null && camera.targetTexture != null)
            return new Vector2(camera.targetTexture.width, camera.targetTexture.height);
        if (canvas.rect.width > 0 && canvas.rect.height > 0) return canvas.rect.size;
        throw new InvalidOperationException("Reference screen canvas has no layout size.");
    }

    private static void Layout(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
#endif
