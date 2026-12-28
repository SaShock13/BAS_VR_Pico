using System;

[Serializable]
public class PartSaveData
{
    public PartSaveData Copy()
    {
        var copy = (PartSaveData)MemberwiseClone();
        if (Transform != null)
            copy.Transform = new TransformSaveData
            {
                LocalPosition = Transform.LocalPosition, LocalRotation = Transform.LocalRotation,
                HasLocalScale = Transform.HasLocalScale, LocalScale = Transform.LocalScale
            };
        return copy;
    }
    public string InstanceId;
    public string PartId;
    public PartType Type;
    public PartLifecycleState LifecycleState;
    public string AttachedSocketId;
    public string AttachedZoneId;
    public string AttachedPartId;
    public PartVisualProperties VisualProperties;
    public bool HasArmCoverOffset;
    public float ArmCoverOffset;
    public float PropellerCoverYaw;
    public UnityEngine.Vector2 CameraMountAngles;
    public bool HasBodyCustomization;
    public BodyCustomizationState BodyCustomization;

    public TransformSaveData Transform;
}
