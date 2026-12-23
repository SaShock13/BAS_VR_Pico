using System;

public struct PartMaterialPanelOpenedEvent : IAppEvent
{
    public string EventId => nameof(PartMaterialPanelOpenedEvent);
    public DateTime Timestamp { get; set; }
    public string InstanceId;
}
