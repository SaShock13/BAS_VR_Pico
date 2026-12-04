using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class CurvedScreenSlider : Slider
{
    public override void OnPointerDown(PointerEventData eventData)
    {
        var raycaster = (eventData.pointerPressRaycast.module ?? eventData.pointerCurrentRaycast.module) as CurvedScreenRaycaster;
        if (raycaster == null) { base.OnPointerDown(eventData); return; }
        bool previous = raycaster.ProjectingControl;
        try { raycaster.ProjectingControl = true; base.OnPointerDown(eventData); }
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
