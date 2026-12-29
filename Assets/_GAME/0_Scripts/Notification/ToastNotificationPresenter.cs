using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

public sealed class ToastNotificationPresenter : MonoBehaviour
{
    [SerializeField] private ToastNotificationView _view;
    [SerializeField, Min(0f)] private float _fadeDuration = 0.25f;
    private readonly Queue<ToastNotification> _queue = new();
    private INotificationService _service;
    [Inject] private IEventBus _events;
    private bool _subscribed;
    private bool _isShowing;
    private ToastNotification? _activeMessage;
    private System.IDisposable _missionSubscription;

    [Inject]
    public void Construct(INotificationService service)
    {
        Unsubscribe();
        _service = service;
        _view.SetAlpha(0f);
        _view.gameObject.SetActive(false);
        if (isActiveAndEnabled) Subscribe();
    }

    private void OnEnable() => Subscribe();

    private void Subscribe()
    {
        if (_service == null || _subscribed) return;
        _service.ToastRequested += OnNotificationRequested;
        _missionSubscription = _events?.Subscribe<MissionToastRequest>(e => OnNotificationRequested(e.Notification));
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed) return;
        _service.ToastRequested -= OnNotificationRequested;
        _missionSubscription?.Dispose();
        _missionSubscription = null;
        _subscribed = false;
    }

    private void OnNotificationRequested(ToastNotification message)
    {
        if (message.Lifetime?.IsCancelled == true) { message.OnCancelled?.Invoke(); return; }
        _queue.Enqueue(message);
        if (!_isShowing) StartCoroutine(ProcessQueue());
    }

    private IEnumerator ProcessQueue()
    {
        _isShowing = true;
        while (_queue.Count > 0)
        {
            var message = _queue.Dequeue();
            if (message.Lifetime?.IsCancelled == true) message.OnCancelled?.Invoke();
            else yield return ShowMessage(message);
        }
        _isShowing = false;
    }

    private IEnumerator ShowMessage(ToastNotification message)
    {
        _activeMessage = message;
        if (!_view.AttachToViewer())
        {
            _activeMessage = null;
            message.OnCancelled?.Invoke();
            Debug.LogWarning("Toast notification has no player camera assigned.", this);
            yield break;
        }
        _view.SetAlpha(0f);
        _view.SetMessage(message);
        _view.gameObject.SetActive(true);
        if (message.Lifetime != null) message.Lifetime.Cancelled += CancelActiveMessage;
        if (message.Sound.HasValue)
            _events.Publish(new PlaySFXRequest { SFXId = message.Sound.Value });
        yield return Fade(0f, 1f);
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, message.Duration));
        yield return Fade(1f, 0f);
        _view.gameObject.SetActive(false);
        if (message.Lifetime != null) message.Lifetime.Cancelled -= CancelActiveMessage;
        _activeMessage = null;
        message.OnDismissed?.Invoke();
    }

    private void CancelActiveMessage()
    {
        StopAllCoroutines();
        var active = _activeMessage;
        if (active?.Lifetime != null) active.Value.Lifetime.Cancelled -= CancelActiveMessage;
        _activeMessage = null;
        _isShowing = false;
        _view.SetAlpha(0f);
        _view.gameObject.SetActive(false);
        active?.OnCancelled?.Invoke();
        if (!_isShowing && isActiveAndEnabled && _queue.Count > 0) StartCoroutine(ProcessQueue());
    }

    private IEnumerator Fade(float from, float to)
    {
        float elapsed = 0f;
        while (elapsed < _fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            _view.SetAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / _fadeDuration)));
            yield return null;
        }
        _view.SetAlpha(to);
    }

    private void OnDisable()
    {
        Unsubscribe();
        StopAllCoroutines();
        var active = _activeMessage;
        if (active?.Lifetime != null) active.Value.Lifetime.Cancelled -= CancelActiveMessage;
        _activeMessage = null;
        active?.OnCancelled?.Invoke();
        while (_queue.Count > 0)
            _queue.Dequeue().OnCancelled?.Invoke();
        _isShowing = false;
        if (_view != null)
        {
            _view.SetAlpha(0f);
            _view.gameObject.SetActive(false);
        }
    }

    private void OnDestroy() => Unsubscribe();
}
