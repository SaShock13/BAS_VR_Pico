
using UnityEngine;

public class PartDomainState 
{

    public bool isLoaded = false;
    public string InstanceId { get; }

    public string DroneId { get; set; }

    public string PartId { get; }



    public PartLifecycleState LifecycleState { get; private set; }
    public string AttachedMountId { get; private set; }
    public bool IsAttachedToZone { get; private set; }
    public string AttachedSocketId => IsAttachedToZone ? null : AttachedMountId;

    public string? AttachedPartInstanceId { get; private set; }

    public PartVisualProperties VisualProperties { get; private set; }
    public PartType Type { get; private set; }
    public float ArmCoverOffset { get; private set; }
    public float PropellerCoverYaw { get; private set; }
    public Vector2 CameraMountAngles { get; private set; }

    public void SetCameraMountAngles(Vector2 angles)
    {
        if (Type == PartType.CameraMount && CameraMountRotation.IsFinite(angles))
            CameraMountAngles = CameraMountRotation.Clamp(angles);
    }

    public void SetPropellerCoverYaw(float degrees)
    {
        if (Type == PartType.PropellerCover && !float.IsNaN(degrees) && !float.IsInfinity(degrees))
            PropellerCoverYaw = Mathf.DeltaAngle(0f, degrees);
    }
    public bool HasBodyCustomization { get; private set; }
    public BodyCustomizationState BodyCustomization { get; private set; } = BodyCustomizationState.Default;

    public void SetBodyCustomization(BodyCustomizationState state)
    {
        if (Type != PartType.Body || !state.IsFinite) return;
        BodyCustomization = state.Clamped();
        HasBodyCustomization = true;
    }

    public void SetArmCoverOffset(float offset)
    {
        if ((Type != PartType.ArmCover && Type != PartType.MotorCover) || float.IsNaN(offset) || float.IsInfinity(offset)) return;
        ArmCoverOffset = Mathf.Clamp(offset, -0.1f, 0.1f);
    }

    public PartDomainState(string instanceId, string partId, PartType type, PartVisualProperties visual)
    {
        InstanceId = instanceId;
        PartId = partId;
        Type = type;
        LifecycleState = PartLifecycleState.Free;
        ///SetVisual(new PartVisualProperties() {Color = Color.gray , Smoothness = 0 });
        SetVisual(visual);
    }

    public void SetVisual(PartVisualProperties visual)
    {
        VisualProperties = visual;
    }

    public void AttachToPartSocket(
    string attachedPartInstanceId,
    string socketId)
    {
        AttachToMount(attachedPartInstanceId, socketId, false);
    }

    internal void AttachToMount(string parentId, string mountId, bool isZone)
    {
        LifecycleState = PartLifecycleState.Installed;
        AttachedPartInstanceId = parentId;
        AttachedMountId = mountId;
        IsAttachedToZone = isZone;
    }

    public void Detach()
    {
        LifecycleState = PartLifecycleState.Free;

        AttachedPartInstanceId = null;
        AttachedMountId = null;
        IsAttachedToZone = false;
    }
}
