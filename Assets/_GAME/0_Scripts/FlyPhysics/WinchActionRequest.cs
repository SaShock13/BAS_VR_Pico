using System;

public struct WinchActionRequest : IAppEvent
{
    public string EventId => nameof(WinchActionRequest);
    public DateTime Timestamp { get; set; }
}
