using System;

public sealed class ManualDroneValidationPassedEvent : IAppEvent
{
    public string EventId => nameof(ManualDroneValidationPassedEvent);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string DroneId { get; }

    public ManualDroneValidationPassedEvent(string droneId) => DroneId = droneId;
}
