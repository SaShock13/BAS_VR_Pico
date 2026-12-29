using System;

public sealed class MissionBriefingEvent : IAppEvent
{
    public string EventId => nameof(MissionBriefingEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Briefing { get; }
    public float Duration { get; }
    public NotificationLifetime Lifetime { get; }

    public MissionBriefingEvent(string briefing, float duration = 0f, NotificationLifetime lifetime = null)
    {
        Briefing = briefing;
        Duration = duration;
        Lifetime = lifetime;
    }
}
