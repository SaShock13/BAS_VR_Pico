using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Zenject;

public sealed class TutorialViewerChangedEvent : IAppEvent
{
    public string EventId => nameof(TutorialViewerChangedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public Camera Viewer;
}

public sealed class TutorialPanelInteractionChangedEvent : IAppEvent
{
    public string EventId => nameof(TutorialPanelInteractionChangedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool Interactive;
}

public sealed class TutorialMissionPanel : MonoBehaviour
{
    [SerializeField] private TutorialCatalog catalog;
    [SerializeField] private Camera viewer;
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text title, progress, body;
    [SerializeField] private RectTransform completionActions, customizationOffer;
    [SerializeField] private RectTransform finishAction;
    [SerializeField] private GameObject repeatAction;
    [SerializeField] private RectTransform nextAction;
    [SerializeField] private TutorialFinishHoldButton finishHold;
    [SerializeField] private MeshFilter assemblyDroneSurface;
    [SerializeField] private MovablePanelView movable;
    [SerializeField] private CanvasGroup interaction;
    [SerializeField] private BaseRaycaster graphicRaycaster;
    [SerializeField] private Vector3 viewerOffset = new(1.1f, -.15f, 1.1f);
    private IEventBus _events;
    private IDisposable _viewerSubscription;
    private Quaternion _heading;
    private bool _subscribed, _active, _placed;
    private bool _completed, _interactive;
    private TutorialKind _kind;
    private int _stepIndex;

    [Inject]
    public void Construct(IEventBus events)
    {
        _events = events;
        if (isActiveAndEnabled) SubscribeViewer();
    }

    private void OnEnable()
    {
        BasLocalization.Changed += OnLanguageChanged;
        if (!_subscribed)
        {
            MissionEvents.MissionStarted += OnStarted;
            MissionEvents.ObjectiveChanged += OnObjective;
            MissionEvents.MissionCompleted += OnCompleted;
            MissionEvents.MissionStopped += OnEnded;
            MissionEvents.MissionFailed += OnFailed;
            _subscribed = true;
        }
        if (panel != null) panel.gameObject.SetActive(false);
        SetActions(false, false);
        SubscribeViewer();
    }

    private void SubscribeViewer()
    {
        if (_events == null || _viewerSubscription != null) return;
        _viewerSubscription = _events.Subscribe<TutorialViewerChangedEvent>(e =>
        {
            if (e.Viewer == null) return;
            viewer = e.Viewer;
            panel.GetComponent<Canvas>().worldCamera = viewer;
            CaptureHeading();
            if (_active && assemblyDroneSurface == null) { _placed = false; Place(); }
        });
    }

    private bool TryGetTutorial(string name, out TutorialKind kind)
    {
        kind = TutorialKind.Assembly;
        if (catalog == null) return false;
        if (catalog.Assembly != null && catalog.Assembly.MissionName == name) return true;
        if (catalog.Customization != null && catalog.Customization.MissionName == name)
        { kind = TutorialKind.Customization; return true; }
        if (catalog.Flight != null && catalog.Flight.MissionName == name)
        { kind = TutorialKind.Flight; return true; }
        return false;
    }

    private void OnStarted(string name)
    {
        _active = TryGetTutorial(name, out _kind);
        _completed = false;
        _placed = false;
        SetActions(false, false);
        if (_active) CaptureHeading();
        else panel.gameObject.SetActive(false);
    }

    private void OnObjective(MissionObjectiveInfo info)
    {
        if (!TryGetTutorial(info.MissionName, out _kind)) { Hide(); return; }
        if (!_active) CaptureHeading();
        _active = true;
        _completed = false;
        _stepIndex = info.CurrentStep;
        SetActions(false, false);
        LocalizedGameText.Set(title, info.MissionName);
        LocalizedGameText.Set(progress, $"Шаг {info.CurrentStep + 1} / {info.TotalSteps}");
        LocalizedGameText.Set(body, info.Objective ?? string.Empty);
        Resize();
        panel.gameObject.SetActive(Place());
    }

    private void Resize()
    {
        const float header = 128f, gap = 18f, bottomPadding = 24f;
        float reserved = _active && completionActions != null ? gap + completionActions.sizeDelta.y : 0f;
        if (customizationOffer != null && customizationOffer.gameObject.activeSelf)
            reserved += gap + customizationOffer.sizeDelta.y;
        float available = panel.rect.height - header - bottomPadding - reserved;
        body.enableAutoSizing = false;
        body.fontSize = 32f;
        float height = Measure();
        while (height > available && body.fontSize > 26f)
        { body.fontSize -= 1f; height = Measure(); }
        var size = body.rectTransform.sizeDelta;
        body.rectTransform.sizeDelta = new Vector2(size.x, height);
        float bottom = height + header;
        if (_active && completionActions != null)
        {
            bottom += gap;
            completionActions.anchoredPosition = new Vector2(0, -bottom);
            bottom += completionActions.sizeDelta.y;
        }
        if (customizationOffer != null && customizationOffer.gameObject.activeSelf)
        {
            bottom += gap;
            customizationOffer.anchoredPosition = new Vector2(0, -bottom);
            bottom += customizationOffer.sizeDelta.y;
        }
        float Measure() => Mathf.Ceil(body.GetPreferredValues(body.text, body.rectTransform.rect.width, Mathf.Infinity).y) + 8f;
    }

    private void OnLanguageChanged()
    {
        if (!_active || !body) return;
        if (body.TryGetComponent<LocalizedGameText>(out var localized)) LocalizedGameText.Set(body, localized.Source);
        Resize();
    }

    private void OnCompleted(string name)
    {
        if (!TryGetTutorial(name, out _kind)) return;
        if (!_active) CaptureHeading();
        _active = true;
        _completed = true;
        LocalizedGameText.Set(title, name);
        LocalizedGameText.Set(progress, "Обучение завершено");
        LocalizedGameText.Set(body, catalog.Get(_kind).CompletionMessage);
        if (string.IsNullOrWhiteSpace(body.text)) LocalizedGameText.Set(body, "Обучение завершено!");
        SetActions(true, _kind == TutorialKind.Assembly);
        Resize();
        panel.gameObject.SetActive(Place());
    }

    private void SetActions(bool completed, bool offer)
    {
        if (finishHold != null) finishHold.CancelHold();
        if (completionActions != null) completionActions.gameObject.SetActive(_active);
        if (repeatAction != null) repeatAction.SetActive(completed);
        if (nextAction != null) nextAction.gameObject.SetActive(_active && !completed);
        if (finishAction != null) finishAction.anchoredPosition = new Vector2(-(panel.rect.width * .25f - 15f), 0f);
        if (customizationOffer != null) customizationOffer.gameObject.SetActive(offer);
        if (interaction != null)
        { interaction.interactable = _active; interaction.blocksRaycasts = _active; }
        if (graphicRaycaster != null) graphicRaycaster.enabled = _active;
        if (_interactive == _active) return;
        _interactive = _active;
        _events?.Publish(new TutorialPanelInteractionChangedEvent { Interactive = _active });
    }

    public void FinishTutorial()
    {
        if (!_active) return;
        if (!_completed) _events?.Publish(new StopTutorialRequest { Kind = _kind });
        Hide();
    }

    public void NextStep()
    {
        if (!_active || _completed || _events == null) return;
        _events.Publish(new SkipTutorialStepRequest { Kind = _kind, StepIndex = _stepIndex });
    }

    public void RepeatTutorial()
    {
        if (!_completed || !_active || _events == null) return;
        var kind = _kind;
        Hide();
        _events.Publish(new StartTutorialRequest { Kind = kind });
    }

    public void BeginCustomization()
    {
        if (!_completed || _kind != TutorialKind.Assembly || _events == null ||
            customizationOffer == null || !customizationOffer.gameObject.activeSelf) return;
        Hide();
        _events.Publish(new StartTutorialRequest { Kind = TutorialKind.Customization });
    }

    public void SkipCustomization()
    {
        if (!_completed || _kind != TutorialKind.Assembly ||
            customizationOffer == null || !customizationOffer.gameObject.activeSelf) return;
        SetActions(true, false);
        Resize();
    }

    private void CaptureHeading()
    {
        if (viewer == null) return;
        var forward = Vector3.ProjectOnPlane(viewer.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
        _heading = Quaternion.LookRotation(forward, Vector3.up);
    }

    private bool Place()
    {
        if (_placed) return true;
        Vector3 position;
        Quaternion rotation;
        if (assemblyDroneSurface != null && assemblyDroneSurface.sharedMesh != null)
        {
            var surface = assemblyDroneSurface.transform;
            var bounds = assemblyDroneSurface.sharedMesh.bounds;
            var center = surface.TransformPoint(new Vector3(bounds.center.x, bounds.center.y, 0));
            position = center - surface.right * (.15f + bounds.size.x * Mathf.Abs(surface.lossyScale.x));
            rotation = surface.rotation;
        }
        else
        {
            if (viewer == null) return false;
            position = viewer.transform.position + _heading * viewerOffset;
            var direction = Vector3.ProjectOnPlane(position - viewer.transform.position, Vector3.up);
            rotation = Quaternion.LookRotation(direction, Vector3.up);
        }
        if (movable != null) movable.SetHomePose(position, rotation);
        else panel.SetPositionAndRotation(position, rotation);
        _placed = true;
        return true;
    }

    private void OnEnded(string name) { if (TryGetTutorial(name, out _)) Hide(); }
    private void OnFailed(string name, string reason) => OnEnded(name);
    private void Hide()
    {
        _active = false; _completed = false; _placed = false;
        SetActions(false, false);
        if (panel != null) panel.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        BasLocalization.Changed -= OnLanguageChanged;
        if (_subscribed)
        {
            MissionEvents.MissionStarted -= OnStarted;
            MissionEvents.ObjectiveChanged -= OnObjective;
            MissionEvents.MissionCompleted -= OnCompleted;
            MissionEvents.MissionStopped -= OnEnded;
            MissionEvents.MissionFailed -= OnFailed;
            _subscribed = false;
        }
        _viewerSubscription?.Dispose(); _viewerSubscription = null;
        Hide();
    }
}
