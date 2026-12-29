using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Zenject;

public sealed class TutorialMenuView : MonoBehaviour
{
    [SerializeField] private TutorialCatalog catalog;
    [SerializeField] private GameObject home, sections, reader;
    [SerializeField] private TMP_Text title, body, progress;
    [SerializeField] private TMP_Dropdown topics;
    [SerializeField] private Button previous, next;
    [SerializeField] private UnityEvent onClose = new();
    private IEventBus _bus;
    [SerializeField] private GameObject currentMissionEntry;
    private ITabletService _tablet;
    private bool _readingMission;
    private bool _entryAllowed = true;
    public void SetMissionEntryAllowed(bool allowed)
    {
        _entryAllowed = allowed;
        if (currentMissionEntry != null) currentMissionEntry.SetActive(allowed && _tablet?.CurrentMissionInfo != null);
    }
    private readonly List<(string Title, string Text)> _pages = new();
    private readonly int[] _bookmarks = new int[3];
    private int _section, _index;

    [Inject] public void Construct(IEventBus bus, [InjectOptional] ITabletService tablet = null)
    {
        _bus = bus;
        if (_tablet != null) _tablet.MissionChanged -= OnMissionChanged;
        _tablet = tablet;
        // Boot has the tutorial catalogue, but no mission tablet service.
        if (_tablet != null) _tablet.MissionChanged += OnMissionChanged;
        OnMissionChanged(_tablet?.CurrentMissionInfo);
    }
    private void OnDestroy() { if (_tablet != null) _tablet.MissionChanged -= OnMissionChanged; }
    private void OnMissionChanged(TabletMissionState state)
    {
        if (currentMissionEntry != null) currentMissionEntry.SetActive(_entryAllowed && state != null);
        if (!_readingMission || !isActiveAndEnabled) return;
        if (state == null) ShowHome(); else ShowCurrentMission();
    }
    public void ShowCurrentMission()
    {
        var state = _tablet?.CurrentMissionInfo;
        if (state == null) { ShowHome(); return; }
        _readingMission = true;
        _pages.Clear();
        _pages.Add(("", state.CurrentStepDefinition ?? ""));
        _index = 0;
        Show(reader);
        topics.gameObject.SetActive(false);
        previous.gameObject.SetActive(false);
        next.gameObject.SetActive(false);
        SetReaderLayout(true);
        Render();
    }
    private void OnEnable() { BasLocalization.Changed += OnLanguageChanged; ShowHome(); }
    private void OnDisable() { BasLocalization.Changed -= OnLanguageChanged; if (topics != null) topics.Hide(); }
    private void OnLanguageChanged() { if (reader.activeSelf) { if (_readingMission) ShowCurrentMission(); else Read((TutorialKind)_section); } }
    public void ShowHome() { _readingMission = false; Show(home); }
    public void ShowSections() { if (_readingMission) { _readingMission = false; Close(); } else Show(sections); }
    public void Close() => onClose.Invoke();
    public void StartAssembly() => StartTutorial(TutorialKind.Assembly);
    public void StartCustomization() => StartTutorial(TutorialKind.Customization);
    public void StartFlight() => StartTutorial(TutorialKind.Flight);
    private void StartTutorial(TutorialKind kind)
    {
        _bus.Publish(new StartTutorialRequest { Kind = kind });
        if (this != null && isActiveAndEnabled) Close();
    }
    public void ReadAssembly() => Read(TutorialKind.Assembly);
    public void ReadCustomization() => Read(TutorialKind.Customization);
    public void ReadFlight() => Read(TutorialKind.Flight);
    private void Read(TutorialKind kind)
    {
        _readingMission = false;
        topics.gameObject.SetActive(true);
        previous.gameObject.SetActive(true);
        next.gameObject.SetActive(true);
        SetReaderLayout(false);
        _section = (int)kind;
        _pages.Clear();
        var mission = catalog.Get(kind);
        Add("Введение", mission.Briefing);
        foreach (var step in mission.Steps)
        {
            string text = step switch
            {
                AssemblyTutorialStepData assembly => assembly.Description,
                CustomizationTutorialStepData customization => customization.Description,
                FlightTutorialStepData flight => flight.Description,
                _ => ""
            };
            text = step.WithControllerNames(text);
            text = BasLocalization.Translate(text);
            string heading = text.Split('\n')[0];
            if (heading.Length > 52) heading = heading.Substring(0, 49) + "…";
            Add(heading, text);
            Add("После шага", step.CompletionMessage);
        }
        Add("Завершение", mission.CompletionMessage);
        var options = new List<string>(_pages.Count);
        for (int i = 0; i < _pages.Count; i++) options.Add((i + 1) + ". " + _pages[i].Title);
        topics.ClearOptions(); topics.AddOptions(options);
        _index = Mathf.Clamp(_bookmarks[_section], 0, Mathf.Max(0, _pages.Count - 1));
        Show(reader); Render();
    }
    private void Add(string heading, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        text = BasLocalization.Translate(text.Trim());
        heading = BasLocalization.Translate(heading);
        int page = 1;
        while (text.Length > 320)
        {
            int cut = text.LastIndexOf(' ', 320, 320);
            if (cut < 1) cut = 320;
            _pages.Add((heading + (page > 1 ? " (" + page + ")" : ""), text.Substring(0, cut)));
            text = text.Substring(cut).TrimStart(); page++;
        }
        if (text.Length > 0) _pages.Add((heading + (page > 1 ? " (" + page + ")" : ""), text));
    }
    public void Previous() { _index = Mathf.Max(0, _index - 1); Render(); }
    public void Next() { _index = Mathf.Min(_pages.Count - 1, _index + 1); Render(); }
    public void SelectTopic(int index) { _index = Mathf.Clamp(index, 0, _pages.Count - 1); Render(); }
    private void Render()
    {
        if (_pages.Count == 0) return;
        if (_readingMission)
        {
            var state = _tablet.CurrentMissionInfo;
            if (state == null) { ShowHome(); return; }
            LocalizedGameText.Set(title, state.MissionName);
            LocalizedGameText.Set(body, _pages[_index].Text);
            LocalizedGameText.SetFormat(progress,
                "Шаг {0} / {1}", state.CurrentStepIndex + 1, state.TotalSteps);
            previous.interactable = _index > 0; next.interactable = _index + 1 < _pages.Count;
            return;
        }
        LocalizedGameText.Set(title, catalog.Get((TutorialKind)_section).MissionName);
        LocalizedGameText.Set(body, _pages[_index].Text);
        LocalizedGameText.Set(progress, (_index + 1) + " / " + _pages.Count);
        topics.SetValueWithoutNotify(_index);
        previous.interactable = _index > 0; next.interactable = _index + 1 < _pages.Count;
        _bookmarks[_section] = _index;
    }
    private void Show(GameObject page)
    {
        if (topics != null) topics.Hide();
        home.SetActive(page == home); sections.SetActive(page == sections); reader.SetActive(page == reader);
    }
    private void SetReaderLayout(bool mission)
    {
        body.rectTransform.sizeDelta = new Vector2(760, mission ? 520 : 350);
        body.rectTransform.anchoredPosition = new Vector2(0, mission ? 35 : 20);
        progress.rectTransform.anchoredPosition = new Vector2(0, mission ? -255 : -190);
    }
}
