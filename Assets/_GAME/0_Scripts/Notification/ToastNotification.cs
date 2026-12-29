public readonly struct ToastNotification
{
    public readonly string Text;
    public readonly NotificationType Type;
    public readonly float Duration;
    public readonly SFXId? Sound;
    public readonly System.Action OnDismissed;
    public readonly System.Action OnCancelled;
    public readonly NotificationLifetime Lifetime;

    public ToastNotification(
        string text,
        NotificationType type,
        float duration,
        SFXId? sound = null, System.Action onDismissed = null, System.Action onCancelled = null,
        NotificationLifetime lifetime = null)
    {
        Text = text;
        Type = type;
        Duration = duration;
        Sound = sound;
        OnDismissed = onDismissed;
        OnCancelled = onCancelled;
        Lifetime = lifetime;
    }
}

public sealed class NotificationLifetime
{
    public bool IsCancelled { get; private set; }
    public event System.Action Cancelled;
    public void Cancel()
    {
        if (IsCancelled) return;
        IsCancelled = true;
        Cancelled?.Invoke();
        Cancelled = null;
    }
}

public sealed class MissionToastRequest : IAppEvent
{
    public string EventId => nameof(MissionToastRequest);
    public System.DateTime Timestamp { get; set; } = System.DateTime.UtcNow;
    public ToastNotification Notification { get; }
    public MissionToastRequest(ToastNotification notification) => Notification = notification;
}
