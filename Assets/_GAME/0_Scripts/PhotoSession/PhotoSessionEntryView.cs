using UnityEngine;
using UnityEngine.UI;
using Zenject;

[RequireComponent(typeof(Button))]
public sealed class PhotoSessionEntryView : MonoBehaviour
{
    private IEventBus _bus;
    private ISelectionService _selection;
    private Clean_AssemblySystem _assembly;
    private Button _button;

    [Inject]
    public void Construct(IEventBus bus, ISelectionService selection, Clean_AssemblySystem assembly)
    {
        _bus = bus; _selection = selection; _assembly = assembly;
        _button = GetComponent<Button>();
        _button.onClick.AddListener(Open);
        _selection.Changed += Refresh;
        Refresh(_selection.Current);
    }
    private void Open() => _bus.Publish(new OpenPhotoSessionRequest());
    private void Refresh(SelectionTarget? target) =>
        _button.interactable = target.HasValue && _assembly.TryGetDroneForPart(target.Value.PartId, out _);
    private void OnDestroy()
    {
        if (_selection != null) _selection.Changed -= Refresh;
        if (_button != null) _button.onClick.RemoveListener(Open);
    }
}
