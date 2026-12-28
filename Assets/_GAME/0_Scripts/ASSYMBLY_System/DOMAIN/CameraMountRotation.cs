using UnityEngine;

public static class CameraMountRotation
{
    public const float MinTilt = -60f;
    public const float MaxTilt = 60f;
    // x = yaw about the fixed base's up axis; y = pitch about the yawed hinge's right axis.
    public static bool IsFinite(Vector2 angles) => !float.IsNaN(angles.x) && !float.IsInfinity(angles.x) &&
        !float.IsNaN(angles.y) && !float.IsInfinity(angles.y);
    public static Vector2 Clamp(Vector2 angles) =>
        new Vector2(Mathf.DeltaAngle(0f, angles.x), Mathf.Clamp(angles.y, MinTilt, MaxTilt));
    public static Quaternion Rotation(Vector2 angles) =>
        Quaternion.AngleAxis(angles.x, Vector3.up) * Quaternion.AngleAxis(angles.y, Vector3.right);
}
