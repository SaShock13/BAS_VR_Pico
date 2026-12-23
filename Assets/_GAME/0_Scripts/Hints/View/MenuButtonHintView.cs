using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Zenject;

// Separate non-raycast graphic preserves selectable, hover and selected colors.
[DisallowMultipleComponent]
public sealed class MenuButtonHintView : MonoBehaviour
{
    [SerializeField] private string targetId;
    private MenuButtonHintService _service;
    private Image _overlay;
    private Selectable _selectable;
    private Coroutine _pulse;
    private bool _subscribed;
    private bool _available = true;
    private bool _focused = true, _paused;
    public string TargetId => targetId;

    [Inject]
    public void Construct(MenuButtonHintService service)
    {
        Unsubscribe();
        _service = service;
        Subscribe();
    }

    public static MenuButtonHintView Attach(Selectable target, string id, MenuButtonHintService service)
    {
        if (target == null) return null;
        var view = target.GetComponent<MenuButtonHintView>();
        if (view == null) view = target.gameObject.AddComponent<MenuButtonHintView>();
        view.targetId = id;
        view.Construct(service);
        return view;
    }

    public void SetAvailable(bool available)
    {
        _available = available;
        Refresh();
    }

    private void OnEnable() => Subscribe();
    private void OnDisable() => Unsubscribe();
    private void OnApplicationFocus(bool focused) { _focused = focused; Refresh(); }
    private void OnApplicationPause(bool paused) { _paused = paused; Refresh(); }

    private void Subscribe()
    {
        if (_subscribed || _service == null || !isActiveAndEnabled) return;
        _service.Changed += Refresh;
        _subscribed = true;
        Refresh();
    }

    private void Unsubscribe()
    {
        if (_subscribed) _service.Changed -= Refresh;
        _subscribed = false;
        StopPulse();
    }

    private void Refresh()
    {
        if (!_subscribed || !_available || !_focused || _paused || !_service.IsHighlighted(targetId))
        { StopPulse(); return; }
        if (_pulse == null) _pulse = StartCoroutine(Pulse());
    }

    private IEnumerator Pulse()
    {
        if (_overlay == null)
        {
            _selectable = GetComponent<Selectable>();
            var child = new GameObject("Mission button hint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            child.transform.SetParent(transform, false);
            _overlay = child.GetComponent<Image>();
            _overlay.raycastTarget = false;
            _overlay.color = new Color(.15f, 1f, .85f, .35f);
            var rect = _overlay.rectTransform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var layout = child.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;
        }
        var wait = new WaitForSecondsRealtime(.45f);
        while (true)
        {
            _overlay.enabled = _selectable == null || _selectable.IsInteractable();
            yield return wait;
            _overlay.enabled = false;
            yield return wait;
        }
    }

    private void StopPulse()
    {
        if (_pulse != null) StopCoroutine(_pulse);
        _pulse = null;
        if (_overlay != null) _overlay.enabled = false;
    }
}
