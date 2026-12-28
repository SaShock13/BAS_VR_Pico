using System;
using UnityEngine;

public static class PartMapper
{
    // =========================
    // DOMAIN to SAVE
    // =========================
    public static PartSaveData ToSaveData(PartDomainState state, Transform transform)
    {
        if (state == null)
            throw new ArgumentNullException(nameof(state));

        var data = new PartSaveData
        {
            InstanceId = state.InstanceId,
            PartId = state.PartId,
            Type = state.Type,
            LifecycleState = state.LifecycleState,
            AttachedPartId = state.AttachedPartInstanceId,
            AttachedSocketId = state.AttachedSocketId,
            AttachedZoneId = state.IsAttachedToZone ? state.AttachedMountId : null,
            VisualProperties = state.VisualProperties,
            HasArmCoverOffset = ArmCoverScaleService.IsCover(state.Type),
            ArmCoverOffset = state.ArmCoverOffset,
            PropellerCoverYaw = state.PropellerCoverYaw,
            CameraMountAngles = state.CameraMountAngles,
            HasBodyCustomization = state.HasBodyCustomization,
            BodyCustomization = state.BodyCustomization
        };

        
            data.Transform = new TransformSaveData
            {
                LocalPosition = transform.localPosition,
                LocalRotation = transform.localRotation,
                HasLocalScale = true,
                LocalScale = PartSpawnAnimator.GetStableLocalScale(transform)
            };

        return data;
    }

    // =========================
    // SAVE to DOMAIN
    // =========================
    public static PartDomainState ToDomain(PartSaveData data)
    {
        if (data == null)
            throw new ArgumentNullException(nameof(data));

        var state = new PartDomainState(data.InstanceId, data.PartId, data.Type, data.VisualProperties);
        state.SetPropellerCoverYaw(data.PropellerCoverYaw);
        state.SetCameraMountAngles(data.CameraMountAngles);
        if (data.HasBodyCustomization) state.SetBodyCustomization(data.BodyCustomization);
        // Older saves stored the fitted offset only in an installed part's local transform.
        state.SetArmCoverOffset(data.HasArmCoverOffset ? data.ArmCoverOffset :
            ArmCoverScaleService.IsCover(data.Type) && data.LifecycleState == PartLifecycleState.Installed &&
            string.IsNullOrEmpty(data.AttachedZoneId) && data.Transform != null
                ? data.Transform.LocalPosition.x : 0f);

        //// Восстановление визуальных параметров
       
        //    state.SetVisual(data.VisualProperties);

        // Восстановление логического состояния
        if (data.LifecycleState == PartLifecycleState.Installed)
        {
            bool isZone = !string.IsNullOrEmpty(data.AttachedZoneId);
            var mountId = isZone ? data.AttachedZoneId : data.AttachedSocketId;
            if (string.IsNullOrEmpty(mountId))
                throw new Exception($"Mount ID is null for installed part {data.InstanceId}");

            state.AttachToMount(data.AttachedPartId, mountId, isZone);
        }
        else
        {
            state.Detach();
        }

        return state;
    }

    // =========================
    // APPLY VIEW -- Применяет трансформ, 
    // =========================
    public static void ApplyToView(PartSaveData data, DronePartView view, PartViewRegistry viewRegistry)   /// todo Реализовать сокетирование и применение визуала
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (view == null) throw new ArgumentNullException(nameof(view));

        ApplyPose(data, view, viewRegistry);
        if (view.TryGetComponent<CameraMountGeometry>(out var cameraMount))
        {
            cameraMount.ApplyAngles(data.CameraMountAngles);
            view.RefreshGeometryBounds();
        }
        if (data.HasBodyCustomization && view.TryGetComponent<CustomizableBody>(out var body) && data.BodyCustomization.IsFinite)
        {
            body.ApplyShape(data.BodyCustomization.Clamped());
            body.CommitGeometry();
        }
        view.ApplyVisualCommitted(data.VisualProperties);
    }

    public static void ApplyPose(PartSaveData data, DronePartView view, PartViewRegistry viewRegistry)
    {

        if (data.LifecycleState == PartLifecycleState.Installed)
        {
            viewRegistry.TryGet(data.AttachedPartId, out var parentView);

            bool isZone = !string.IsNullOrEmpty(data.AttachedZoneId);
            MountPoint mount = isZone
                ? parentView.GetMountingZone(data.AttachedZoneId)
                : parentView.GetSocket(data.AttachedSocketId);
            if (mount == null)
                throw new Exception($"Mount not found: {data.AttachedZoneId ?? data.AttachedSocketId}");

            view.AttachTo(mount.transform);
            view.transform.localPosition = data.Transform.LocalPosition;
            view.transform.localRotation = data.Transform.LocalRotation;
        }
        else
        {
            if (view.transform.parent != null) view.Detach();
            if (data.Transform != null)
            {
                view.transform.position = data.Transform.LocalPosition;
                view.transform.rotation = data.Transform.LocalRotation;
            }

            //view.Detach(); // ???? ???? ??????
        }

        ApplySavedScale(data.Transform, view.transform);
    }

    public static void ApplySavedScale(TransformSaveData data, Transform target)
    {
        if (data != null && data.HasLocalScale)
        {
            target.localScale = data.LocalScale;
            if (target.TryGetComponent<DronePartView>(out var view)) view.RefreshScaleIndependentMounts();
        }
    }
}
