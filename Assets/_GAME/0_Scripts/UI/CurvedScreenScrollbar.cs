using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class CurvedScreenScrollbar : Scrollbar
{
    private bool curvedPress;

    public override void OnPointerDown(PointerEventData eventData)
    {
        var raycaster = (eventData.pointerPressRaycast.module ?? eventData.pointerCurrentRaycast.module) as CurvedScreenRaycaster;
        if (raycaster == null) { base.OnPointerDown(eventData); return; }
        if (!IsActive() || !IsInteractable() || eventData.button != PointerEventData.InputButton.Left) return;

        // Use the base drag math for the handle and immediate track clicks,
        // without repeating movement while the trigger remains held.
        Select();
        curvedPress = true;
        DoStateTransition(SelectionState.Pressed, false);
        bool previous = raycaster.ProjectingControl;
        try
        {
            raycaster.ProjectingControl = true;
            base.OnBeginDrag(eventData);
            base.OnDrag(eventData);
        }
        finally { raycaster.ProjectingControl = previous; }
    }

    public override void OnBeginDrag(PointerEventData eventData)
    {
        if (curvedPress) return; // Keep the grab offset captured at pointer-down.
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

    public override void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) curvedPress = false;
        base.OnPointerUp(eventData);
    }

    protected override void OnDisable()
    {
        curvedPress = false;
        base.OnDisable();
    }
}
