using System;

public sealed class OpenPhotoSessionRequest : IAppEvent
{
    public string EventId => nameof(OpenPhotoSessionRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public enum PhotoStudioAction
{
    RotateDrone, AddLight, SelectLight, MoveLight, RotateLight, LightType,
    Red, Green, Blue, Intensity, Capture, Menu, Gallery, Previous, Next, CloseGallery, Return,
    ToggleLight, DeleteLight, ViewX, ViewY, ViewZ, ResetView
}

public sealed class PhotoStudioRequest : IAppEvent
{
    public string EventId => nameof(PhotoStudioRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public PhotoStudioAction Action;
    public float Value;
}
