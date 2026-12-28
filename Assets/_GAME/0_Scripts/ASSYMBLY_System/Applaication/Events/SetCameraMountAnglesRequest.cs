using System;
using UnityEngine;

public struct SetCameraMountAnglesRequest : IAppEvent
{
    public string EventId => nameof(SetCameraMountAnglesRequest);
    public string InstanceId;
    public Vector2 Angles;
    public DateTime Timestamp { get; set; }
}
