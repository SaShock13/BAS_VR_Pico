using System;
using Zenject;

public sealed class MissionFeedbackService : IInitializable, IDisposable
{
    private readonly IEventBus _events;
    private readonly INotificationService _notifications;
    private IDisposable _subscription;
    private IDisposable _briefingSubscription;

    public MissionFeedbackService(IEventBus events, INotificationService notifications)
    {
        _events = events;
        _notifications = notifications;
    }

    public void Initialize()
    {
        if (_subscription == null)
            _subscription = _events.Subscribe<MissionCompletionFeedbackEvent>(OnCompleted);
        if (_briefingSubscription == null)
            _briefingSubscription = _events.Subscribe<MissionBriefingEvent>(OnBriefing);
    }

    private void OnBriefing(MissionBriefingEvent briefing)
    {
        if (!string.IsNullOrWhiteSpace(briefing.Briefing))
        {
            if (briefing.Lifetime != null)
                _events.Publish(new MissionToastRequest(new ToastNotification(briefing.Briefing,
                    NotificationType.Info, briefing.Duration > 0f ? briefing.Duration : 3f, lifetime: briefing.Lifetime)));
            else _notifications.Info(briefing.Briefing, briefing.Duration > 0f ? briefing.Duration : 3f);
        }
    }

    private void OnCompleted(MissionCompletionFeedbackEvent feedback)
    {
        if (feedback.Lifetime?.IsCancelled == true) return;
        var message = feedback.Message;
        if (string.IsNullOrWhiteSpace(message) && feedback.OnDismissed != null)
            message = "Поздравляю, вы завершили миссию! Сейчас вы перейдёте в полёт.";
        if (!string.IsNullOrWhiteSpace(message))
        {
            if (feedback.Lifetime != null)
            {
                if (_events.GetSubscriberCount<MissionToastRequest>() == 0)
                {
                    feedback.OnCancelled?.Invoke();
                    return;
                }
                _events.Publish(new MissionToastRequest(new ToastNotification(message, NotificationType.Info,
                    feedback.Duration > 0f ? feedback.Duration : (feedback.IsMissionComplete ? 4f : 3f), feedback.Sound,
                    feedback.OnDismissed, feedback.OnCancelled, feedback.Lifetime)));
                return;
            }
            _notifications.Success(message, feedback.Sound,
                feedback.Duration > 0f ? feedback.Duration : (feedback.IsMissionComplete ? 4f : 3f),
                feedback.OnDismissed, feedback.OnCancelled);
        }
    }

    public void Dispose()
    {
        _subscription?.Dispose();
        _subscription = null;
        _briefingSubscription?.Dispose();
        _briefingSubscription = null;
    }
}
