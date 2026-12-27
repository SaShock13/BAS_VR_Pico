using System;
using TMPro;
using UnityEngine;

[ExecuteAlways, RequireComponent(typeof(RectTransform))]
public sealed class TutorialPanelCurve : MonoBehaviour
{
    [SerializeField] private Vector2[] contour = Array.Empty<Vector2>();
    private RectTransform _rect;
    private TMP_Text[] _labels;
    public int SegmentCount => Mathf.Max(0, contour.Length - 1);
    public float Cut(int index) => contour[index].x * _rect.rect.width;

    public void Configure(Vector2[] points)
    {
        contour = points;
        _rect = (RectTransform)transform;
    }

    private void OnEnable()
    {
        _rect = (RectTransform)transform;
        _labels = GetComponentsInChildren<TMP_Text>(true);
        foreach (var label in _labels) { label.OnPreRenderText += BendText; label.SetVerticesDirty(); }
    }

    private void OnDisable()
    {
        if (_labels == null) return;
        foreach (var label in _labels)
            if (label != null) { label.OnPreRenderText -= BendText; label.SetVerticesDirty(); }
    }

    public float Depth(float x)
    {
        if (contour.Length < 2) return 0;
        float normalized = x / _rect.rect.width;
        int i = 1;
        while (i < contour.Length - 1 && contour[i].x < normalized) i++;
        var a = contour[i - 1]; var b = contour[i];
        return Mathf.Lerp(a.y, b.y, Mathf.InverseLerp(a.x, b.x, normalized)) * _rect.rect.width;
    }

    private void BendText(TMP_TextInfo info)
    {
        var text = info.textComponent.transform;
        var toPanel = transform.worldToLocalMatrix * text.localToWorldMatrix;
        var toText = toPanel.inverse;
        foreach (var mesh in info.meshInfo)
            for (int i = 0; i < mesh.vertexCount; i++)
            {
                var vertex = toPanel.MultiplyPoint3x4(mesh.vertices[i]);
                vertex.z = Depth(vertex.x) - 2f;
                mesh.vertices[i] = toText.MultiplyPoint3x4(vertex);
            }
    }
}
