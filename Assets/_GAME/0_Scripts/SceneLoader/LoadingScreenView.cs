using UnityEngine;
using UnityEngine.UI;

public sealed class LoadingScreenView : MonoBehaviour
{
    [SerializeField] private Canvas canvas;
    [SerializeField] private RectTransform progressFill;

    private Transform _head;
    private int _displayedPercent = -1;

    internal bool IsConfigured => canvas != null && progressFill != null;

    internal void Follow(Camera camera)
    {
        _head = camera != null ? camera.transform : null;
        canvas.enabled = _head != null;
        PositionPanel();
    }

    internal void ShowProgress(float progress)
    {
        var percent = Mathf.FloorToInt(Mathf.Clamp01(progress) * 100f);
        if (percent <= _displayedPercent) return;
        _displayedPercent = percent;
        progressFill.anchorMax = new Vector2(percent / 100f, 1f);
    }

    private void LateUpdate() => PositionPanel();

    private void PositionPanel()
    {
        if (_head == null) return;
        transform.SetPositionAndRotation(_head.position + _head.forward * 0.9f, _head.rotation);
    }
}
