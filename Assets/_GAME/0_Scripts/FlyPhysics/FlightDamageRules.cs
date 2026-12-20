using System;
using UnityEngine;

[Serializable]
public sealed class FlightDamageRules
{
    [Tooltip("Impact severity in m/s, based on impulse per unit mass and normal approach speed.")]
    [Min(0.1f)] public float propellerThreshold = 0.75f;
    [Min(0.1f)] public float guardThreshold = 1.8f;
    [Min(0.1f)] public float frameThreshold = 5.4f;

    public float Threshold(PartType type) => type switch
    {
        PartType.Propeller => propellerThreshold,
        PartType.PropellerCover => guardThreshold,
        _ => frameThreshold
    };
}

internal sealed class FlightEndedEvent : IAppEvent
{
    public string EventId => nameof(FlightEndedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Message { get; }
    public float PanelDelay { get; }
    public FlightRecords.Entry[] Records { get; }
    public FlightRecords.Entry Result { get; }
    public Action PreparePanel { get; }

    public FlightEndedEvent(string message, float panelDelay = 0f,
        FlightRecords.Entry[] records = null, FlightRecords.Entry result = null, Action preparePanel = null)
    {
        Message = message;
        PanelDelay = panelDelay;
        Records = records;
        Result = result;
        PreparePanel = preparePanel;
    }
}
