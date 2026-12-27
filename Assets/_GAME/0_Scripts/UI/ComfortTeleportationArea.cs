using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

// Reuses scene colliders. Clearance work happens only when requesting a teleport.
public sealed class ComfortTeleportationArea : TeleportationArea
{
    private readonly Collider[] obstacles = new Collider[32];

    protected override bool GenerateTeleportRequest(IXRInteractor interactor, RaycastHit hit, ref TeleportRequest request)
    {
        if (Vector3.Dot(hit.normal, Vector3.up) < .819f) return false; // 35 degrees
        var rig = interactor.transform.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
        float height = rig && rig.Camera ? Mathf.Clamp(rig.CameraInOriginSpaceHeight, 1.4f, 2.2f) : 1.8f;
        int count = Physics.OverlapCapsuleNonAlloc(hit.point + Vector3.up * .4f,
            hit.point + Vector3.up * (height - .25f), .25f, obstacles, ~0, QueryTriggerInteraction.Ignore);
        if (count == obstacles.Length) return false;
        for (int i = 0; i < count; i++)
        {
            var obstacle = obstacles[i];
            if (rig && obstacle.transform.IsChildOf(rig.transform)) continue;
            return false;
        }
        return base.GenerateTeleportRequest(interactor, hit, ref request);
    }
}
