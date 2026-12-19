using System;
using UnityEngine;

[Serializable]
public sealed class FlightDamageRules
{
    [Tooltip("Collision impulse divided by drone mass, in m/s.")]
    [Min(0.1f)] public float propellerThreshold = 1.8f;
    [Min(0.1f)] public float guardThreshold = 3.2f;
    [Min(0.1f)] public float frameThreshold = 5.5f;

    public float Threshold(PartType type) => type switch
    {
        PartType.Propeller => propellerThreshold,
        PartType.PropellerCover => guardThreshold,
        _ => frameThreshold
    };
}

public sealed class FlightCrashedEvent : IAppEvent
{
    public string EventId => nameof(FlightCrashedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Reason { get; }
    public FlightCrashedEvent(string reason) => Reason = reason;
}
