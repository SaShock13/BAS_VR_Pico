using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

public class AssemblyMenuView : MonoBehaviour
{
    [SerializeField] private Button[] categories;
    [SerializeField] private GameObject[] groups;
    [SerializeField] private Button previous;
    [SerializeField] private Button next;
    [SerializeField] private ObjectRowManager[] rows;
    private int selected;
    private IDisposable _wireToolState;
    private Button _wireButton;
    private MenuButtonHintView[] _categoryHints;

    [Inject]
    private void AddWireButton(IEventBus bus, MenuButtonHintService hints)
    {
        _categoryHints = new MenuButtonHintView[categories.Length];
        for (int i = 0; i < categories.Length; i++)
        {
            _categoryHints[i] = MenuButtonHintView.Attach(categories[i], "Category." + categories[i].name, hints);
            _categoryHints[i].SetAvailable(i != selected);
        }
        if (next == null || next.transform.parent is not RectTransform menu) return;
        var wire = Instantiate(next, menu, false);
        _wireButton = wire;
        wire.name = "Wire";
        var rect = (RectTransform)wire.transform;
        rect.anchorMin = rect.anchorMax = Vector2.one;
        rect.anchoredPosition = new Vector2(-137, -49);
        rect.sizeDelta = new Vector2(250, 72);
        var label = wire.GetComponentInChildren<TMP_Text>(true);
        var textRect = label.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        LocalizedGameText.Set(label, "Провод");
        if (wire.TryGetComponent<MenuTooltip>(out var tooltip))
            tooltip.Configure("Взять универсальный провод или отменить подключение.");
        wire.onClick = new Button.ButtonClickedEvent();
        wire.onClick.AddListener(() => bus.Publish(new ToggleElectricalWireToolRequest()));
        _wireToolState = bus.Subscribe<ElectricalWireToolChangedEvent>(state =>
            LocalizedGameText.Set(label, state.Active ? "Отменить провод" : "Провод"));
        RefreshWireButton();
    }

    private void OnEnable()
    {
        DroneValidationSettings.Changed += RefreshWireButton;
        RefreshWireButton();
    }

    private void OnDisable() => DroneValidationSettings.Changed -= RefreshWireButton;

    private void RefreshWireButton()
    {
        if (_wireButton != null)
            _wireButton.gameObject.SetActive(DroneValidationSettings.WiringValidation);
    }

    private void OnDestroy() => _wireToolState?.Dispose();

    private void Awake()
    {
        for (int i = 0; i < categories.Length; i++)
        {
            int index = i;
            categories[i].onClick.AddListener(() => SelectCategory(index));
        }
        previous.onClick.AddListener(PreviousPage);
        next.onClick.AddListener(NextPage);
        SelectCategory(0);
    }

    public void SelectCategory(int index)
    {
        if (index < 0 || index >= categories.Length) return;
        selected = index;
        if (_categoryHints != null)
            for (int i = 0; i < _categoryHints.Length; i++) _categoryHints[i].SetAvailable(i != selected);
        for (int i = 0; i < groups.Length; i++) groups[i].SetActive(i == index);
        if (rows != null && index < rows.Length && rows[index] != null) rows[index].RefreshLayout();
    }

    public void PreviousPage()
    {
        if (rows != null && selected < rows.Length && rows[selected] != null) rows[selected].PreviousPage();
    }

    public void NextPage()
    {
        if (rows != null && selected < rows.Length && rows[selected] != null) rows[selected].NextPage();
    }
}
