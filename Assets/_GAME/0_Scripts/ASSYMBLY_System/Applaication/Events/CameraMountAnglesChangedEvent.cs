using System;

public struct CameraMountAnglesChangedEvent : IAppEvent
{
    public string EventId => nameof(CameraMountAnglesChangedEvent);
    public string InstanceId;
    public DateTime Timestamp { get; set; }
}
