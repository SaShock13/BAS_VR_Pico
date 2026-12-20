using System;
using UnityEngine;

public class PartDublicatedEvent:IAppEvent
{
    //public DronePart OriginPart { get; set; } = null;
    public string EventId => "PartDeletedEvent";
    public Vector3 Position { get; set; }
    public Vector3? EffectBasePosition { get; set; }
    public float LiftHeight { get; set; } = 0.2f;

    public DateTime Timestamp { get; set; }
}
