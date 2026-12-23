using System;

public sealed class ElectricalWireRequest : IAppEvent
{
    public string EventId => nameof(ElectricalWireRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string FirstPartId;
    public string SecondPartId;
    public string FirstPortId;
    public string SecondPortId;
    public bool Disconnect;
}

public sealed class ElectricalWiringChangedEvent : IAppEvent
{
    public string EventId => nameof(ElectricalWiringChangedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class ToggleElectricalWireToolRequest : IAppEvent
{
    public string EventId => nameof(ToggleElectricalWireToolRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public sealed class ElectricalWireToolChangedEvent : IAppEvent
{
    public string EventId => nameof(ElectricalWireToolChangedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool Active;
}
