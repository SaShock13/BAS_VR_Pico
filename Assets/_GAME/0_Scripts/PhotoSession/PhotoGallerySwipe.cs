using UnityEngine;
using UnityEngine.EventSystems;

public sealed class PhotoGallerySwipe : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public System.Action<int> Navigate;
    private Vector2 _start;
    private bool _valid;
    public void OnBeginDrag(PointerEventData data)
    {
        _valid = RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, data.position, data.pressEventCamera, out _start);
    }
    public void OnDrag(PointerEventData data) { }
    public void OnEndDrag(PointerEventData data)
    {
        if (!_valid || !RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, data.position, data.pressEventCamera, out var point)) return;
        _valid = false;
        float delta = point.x - _start.x;
        if (Mathf.Abs(delta) >= 60f) Navigate?.Invoke(delta < 0f ? 1 : -1);
    }
}
