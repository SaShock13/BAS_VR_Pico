using System;

public struct SetBodyCustomizationRequest : IAppEvent
{
    public string EventId => nameof(SetBodyCustomizationRequest);
    public DateTime Timestamp { get; set; }
    public string InstanceId;
    public BodyCustomizationState State;
}

public struct CommitBodyCustomizationRequest : IAppEvent
{
    public string EventId => nameof(CommitBodyCustomizationRequest);
    public DateTime Timestamp { get; set; }
    public string InstanceId;
}

public struct BodyCustomizationChangedEvent : IAppEvent
{
    public string EventId => nameof(BodyCustomizationChangedEvent);
    public DateTime Timestamp { get; set; }
    public string InstanceId;
}
