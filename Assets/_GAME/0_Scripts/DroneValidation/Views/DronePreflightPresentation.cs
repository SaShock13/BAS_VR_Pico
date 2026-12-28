using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

public sealed class DronePreflightPresentation : MonoBehaviour
{
    private readonly List<Renderer> _hiddenRenderers = new();
    private DronePartView[] _parts;
    private Transform _source;
    private Transform _preview;
    private GameObject _panel;
    private TMP_Text _checks;
    private TMP_Text _summary;
    private Button _confirm;
    private bool _closing;
    private Action _onClosed;
    private Action<ValidationGroupResult> _onStepStarted;
    private bool _atInspectionPosition;
    private Transform _viewer;

    private const float LookAwayDot = 0.7071f; // 45 degrees from the panel center.
    private const float LookAwayDelay = 0.35f;
    private const float TurntableDegreesPerSecond = 24f;

    internal static DronePreflightPresentation Open(Clean_AssemblySystem assembly, string droneId,
        DroneReadinessResult result, TMP_FontAsset font, Action onPresented, Action onClosed = null,
        Action<ValidationGroupResult> onStepStarted = null)
    {
        var source = assembly.GetViewById(droneId);
        var camera = Camera.main;
        if (source == null || camera == null) return null;

        var host = new GameObject("Drone Preflight");
        try
        {
            SceneManager.MoveGameObjectToScene(host, source.gameObject.scene);
            var view = host.AddComponent<DronePreflightPresentation>();
            view._onClosed = onClosed;
            view._onStepStarted = onStepStarted;
            view._source = source.transform;
            var parts = source.GetComponentsInChildren<DronePartView>();
            foreach (var part in parts)
            {
                if (!part.IsGrabbed) continue;
                view.CloseImmediately();
                return null;
            }

            var preview = new GameObject("Drone Preview");
            view._preview = preview.transform;
            view._preview.SetParent(host.transform, false);
            view._preview.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            if (!preview.AddComponent<DroneTransferFlight>().CopyAppearance(source, assembly))
            {
                view.CloseImmediately();
                return null;
            }

            var head = view._viewer = camera.transform;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            var center = head.position + forward * 1.25f - Vector3.up * 0.14f;
            int stepCount = 0;
            foreach (var group in result.Groups) stepCount += Mathf.Max(1, group.Steps.Count);
            view.BuildPanel(camera, center + right * 0.31f, Quaternion.LookRotation(forward), font, stepCount);
            foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                view._hiddenRenderers.Add(renderer);
                renderer.forceRenderingOff = true;
            }

            view._parts = parts;
            foreach (var part in parts) part.IsInPreflightPresentation = true;
            view.StartCoroutine(view.Present(center - right * 0.34f, result, onPresented));
            view.StartCoroutine(view.TrackPresentation());
            return view;
        }
        catch (Exception exception)
        {
            host.SetActive(false);
            Destroy(host);
            Debug.LogException(exception);
            return null;
        }
    }

    private void BuildPanel(Camera camera, Vector3 position, Quaternion rotation, TMP_FontAsset font, int stepCount)
    {
        float extraHeight = Mathf.Max(0, stepCount - 3) * 44f;
        float halfExtra = extraHeight * 0.5f;
        var rect = CreateRect("Preflight Panel", transform, Vector2.zero, new Vector2(560, 450 + extraHeight));
        _panel = rect.gameObject;
        rect.SetPositionAndRotation(position, rotation);
        rect.localScale = Vector3.one * 0.001f;

        var canvas = _panel.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;
        _panel.AddComponent<TrackedDeviceGraphicRaycaster>();
        var background = _panel.AddComponent<AlyxPanelGraphic>();
        background.HeaderHeight = 72f;
        background.raycastTarget = false;

        Text("Предполётная проверка", rect, new Vector2(0, 180 + halfExtra), new Vector2(504, 54), font, 34);
        _checks = Text("", rect, new Vector2(0, 61), new Vector2(504, 164 + extraHeight), font, 29);
        _checks.alignment = TextAlignmentOptions.TopLeft;
        _summary = Text("", rect, new Vector2(0, -89 - halfExtra), new Vector2(504, 126), font, 28);
        _summary.alignment = TextAlignmentOptions.TopLeft;
        _summary.enableAutoSizing = true;
        _summary.fontSizeMin = 18;
        _summary.fontSizeMax = 28;
        _summary.overflowMode = TextOverflowModes.Ellipsis;

        var button = CreateRect("Confirm", rect, new Vector2(0, -186 - halfExtra), new Vector2(504, 52));
        var image = button.gameObject.AddComponent<Image>();
        _confirm = button.gameObject.AddComponent<Button>();
        _confirm.targetGraphic = image;
        AmberUiTheme.StyleControl(_confirm);
        _confirm.onClick.AddListener(ReturnDrone);
        Text("Понятно", button, Vector2.zero, button.sizeDelta, font, 30);
        button.gameObject.SetActive(false);
    }

    private static RectTransform CreateRect(string title, Transform parent, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(title, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static TMP_Text Text(string value, Transform parent, Vector2 position, Vector2 size,
        TMP_FontAsset font, float fontSize)
    {
        var label = CreateRect("Label", parent, position, size).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        LocalizedGameText.Set(label, value);
        label.fontSize = fontSize;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.richText = false;
        label.color = AmberUiTheme.Text;
        return label;
    }

    private IEnumerator Present(Vector3 target, DroneReadinessResult result, Action onPresented)
    {
        LocalizedGameText.Set(_checks, "Подготовка к проверке…");
        yield return Move(target, GetPreviewScale(), _preview.rotation);
        _atInspectionPosition = true;
        LocalizedGameText.Set(_checks, "");
        foreach (var group in result.Groups)
        {
            if (group.Steps.Count == 0)
            {
                yield return ShowStep(group);
                continue;
            }

            foreach (var step in group.Steps)
                yield return ShowStep(step);
        }

        var details = result.GetDetailsText();
        LocalizedGameText.Set(_summary, details.Length == 0 ? result.StatusText : result.StatusText + "\n" + details);
        _summary.color = result.IsReady && details.Length == 0
            ? new Color(0.53f, 0.93f, 0.67f)
            : new Color(1f, 0.76f, 0.39f);
        _confirm.gameObject.SetActive(true);
        onPresented?.Invoke();
    }

    private float GetPreviewScale()
    {
        var bounds = new Bounds(_preview.position, Vector3.zero);
        foreach (var renderer in _preview.GetComponentsInChildren<MeshRenderer>())
            bounds.Encapsulate(renderer.bounds);
        return Mathf.Min(1f, 0.22f / Mathf.Max(0.01f, bounds.extents.magnitude));
    }

    private IEnumerator ShowStep(ValidationGroupResult step)
    {
        var prefix = _checks.text + step.GroupName;
        var beat = new WaitForSecondsRealtime(0.35f);
        LocalizedGameText.Set(_checks, prefix + "  ·");
        _onStepStarted?.Invoke(step);
        yield return beat;
        LocalizedGameText.Set(_checks, prefix + "  ··");
        yield return beat;
        LocalizedGameText.Set(_checks, prefix + "  ···");
        yield return beat;
        LocalizedGameText.Set(_checks, prefix + "  ·");
        yield return beat;
        var status = !step.IsPassed ? "не пройдено"
            : step.Messages.Exists(message => message.Severity == ValidationSeverity.Warning)
                ? "есть предупреждения"
                : "пройдено";
        LocalizedGameText.Set(_checks, $"{prefix} — {status}\n");
        yield return new WaitForSecondsRealtime(0.55f);
    }

    private IEnumerator TrackPresentation()
    {
        float awayTime = 0f;
        while (_viewer != null && _source != null)
        {
            var towardPanel = (_panel.transform.position - _viewer.position).normalized;
            var lookingAway = Vector3.Dot(_viewer.forward, towardPanel) < LookAwayDot;
            awayTime = lookingAway ? awayTime + Time.unscaledDeltaTime : 0f;
            if (awayTime >= LookAwayDelay) break;

            if (_atInspectionPosition)
                _preview.Rotate(Vector3.up, TurntableDegreesPerSecond * Time.unscaledDeltaTime, Space.World);
            yield return null;
        }
        ReturnDrone();
    }

    private IEnumerator Move(Vector3 target, float scale, Quaternion targetRotation)
    {
        var start = _preview.position;
        var startScale = _preview.localScale;
        var startRotation = _preview.rotation;
        var targetScale = Vector3.one * scale;
        const float duration = 0.65f;
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            var progress = Mathf.SmoothStep(0f, 1f, time / duration);
            _preview.position = Vector3.Lerp(start, target, progress);
            _preview.localScale = Vector3.Lerp(startScale, targetScale, progress);
            _preview.rotation = Quaternion.Slerp(startRotation, targetRotation, progress);
            yield return null;
        }

        _preview.SetPositionAndRotation(target, targetRotation);
        _preview.localScale = targetScale;
    }

    internal void ReturnDrone()
    {
        if (_closing) return;
        _closing = true;
        StopAllCoroutines();
        _panel.SetActive(false);
        NotifyClosed();
        StartCoroutine(ReturnToAssembly());
    }

    private IEnumerator ReturnToAssembly()
    {
        if (_source != null) yield return Move(_source.position, 1f, _source.rotation);
        CloseImmediately();
    }

    internal void CloseImmediately()
    {
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    private void NotifyClosed()
    {
        var callback = _onClosed;
        _onClosed = null;
        callback?.Invoke();
    }

    private void OnDisable()
    {
        NotifyClosed();
        foreach (var renderer in _hiddenRenderers)
            if (renderer != null) renderer.forceRenderingOff = false;
        _hiddenRenderers.Clear();
        if (_parts == null) return;
        foreach (var part in _parts)
            if (part != null) part.IsInPreflightPresentation = false;
        _parts = null;
    }
}
