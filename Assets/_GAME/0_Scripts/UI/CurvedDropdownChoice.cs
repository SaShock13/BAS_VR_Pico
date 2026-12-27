using UnityEngine;
using UnityEngine.EventSystems;

// Runs after the TMP-created Toggle. If it already sent a change, do nothing.
public sealed class CurvedDropdownChoice : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
{
    private CurvedScreenDropdown _owner;
    private int _revision;
    public void Initialize(CurvedScreenDropdown owner) => _owner = owner;

    public void OnPointerDown(PointerEventData data)
    {
        if (_owner != null) _revision = _owner.SelectionRevision;
    }

    public void OnPointerClick(PointerEventData data)
    {
        if (_owner != null && data.button == PointerEventData.InputButton.Left)
            _owner.ConfirmChoice(transform.GetSiblingIndex() - 1, _revision);
    }
}
