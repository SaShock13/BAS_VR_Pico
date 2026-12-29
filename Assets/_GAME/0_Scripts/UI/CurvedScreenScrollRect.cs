using UnityEngine.EventSystems;
using UnityEngine.UI;

// The curved panel supplies canvas pixels, so drag conversion must use its camera.
public sealed class CurvedScreenScrollRect : ScrollRect
{
    public override void OnBeginDrag(PointerEventData eventData)
    {
        var raycaster = eventData.pointerPressRaycast.module as CurvedScreenRaycaster;
        if (raycaster == null) { base.OnBeginDrag(eventData); return; }
        bool previous = raycaster.ProjectingControl;
        try { raycaster.ProjectingControl = true; base.OnBeginDrag(eventData); }
        finally { raycaster.ProjectingControl = previous; }
    }

    public override void OnDrag(PointerEventData eventData)
    {
        var raycaster = eventData.pointerPressRaycast.module as CurvedScreenRaycaster;
        if (raycaster == null) { base.OnDrag(eventData); return; }
        bool previous = raycaster.ProjectingControl;
        try { raycaster.ProjectingControl = true; base.OnDrag(eventData); }
        finally { raycaster.ProjectingControl = previous; }
    }
}
