using TMPro;
using UnityEngine;

// TMP suppresses onValueChanged when the clicked option already equals value.
// A material/preset choice is an explicit apply action, including that case.
public sealed class CurvedScreenDropdown : TMP_Dropdown
{
    internal int SelectionRevision { get; private set; }

    protected override void OnEnable()
    {
        base.OnEnable();
        onValueChanged.AddListener(RecordSelection);
    }

    protected override void OnDisable()
    {
        onValueChanged.RemoveListener(RecordSelection);
        base.OnDisable();
    }

    private void RecordSelection(int _) => SelectionRevision++;

    protected override DropdownItem CreateItem(DropdownItem template)
    {
        var item = base.CreateItem(template);
        item.gameObject.AddComponent<CurvedDropdownChoice>().Initialize(this);
        return item;
    }

    internal void ConfirmChoice(int index, int revision)
    {
        if (!IsActive() || !IsInteractable() || revision != SelectionRevision ||
            index < 0 || index >= options.Count) return;
        if (value != index) value = index;
        else onValueChanged.Invoke(index);
        Hide();
    }

#if UNITY_EDITOR
    // Allow authoring/verification of popup choices without entering Play Mode.
    protected override void DestroyDropdownList(GameObject list)
    {
        if (Application.isPlaying) base.DestroyDropdownList(list);
        else DestroyImmediate(list);
    }

    protected override void DestroyBlocker(GameObject blocker)
    {
        if (Application.isPlaying) base.DestroyBlocker(blocker);
        else DestroyImmediate(blocker);
    }
#endif
}
