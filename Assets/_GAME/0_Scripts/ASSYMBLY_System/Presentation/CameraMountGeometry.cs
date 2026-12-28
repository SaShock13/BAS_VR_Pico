using UnityEngine;

[DisallowMultipleComponent]
public sealed class CameraMountGeometry : MonoBehaviour
{
    [SerializeField] private Transform upperPivot;
    public Transform UpperPivot => upperPivot;
    public void ApplyAngles(Vector2 angles)
    {
        if (upperPivot != null && CameraMountRotation.IsFinite(angles))
            upperPivot.localRotation = CameraMountRotation.Rotation(CameraMountRotation.Clamp(angles));
    }
}
