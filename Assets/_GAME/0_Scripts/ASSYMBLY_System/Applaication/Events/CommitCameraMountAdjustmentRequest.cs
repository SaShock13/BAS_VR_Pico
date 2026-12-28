using System;

public struct CommitCameraMountAdjustmentRequest : IAppEvent
{
    public string EventId => nameof(CommitCameraMountAdjustmentRequest);
    public string InstanceId;
    public DateTime Timestamp { get; set; }
}
