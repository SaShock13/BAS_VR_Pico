using UnityEngine;

// Environment scenes have no DI container or XR rig.
public sealed class FlightEnvironmentContext : MonoBehaviour
{
    public Transform playerSpawn;
    public Transform missionStart;
    [Min(0.1f)] public float missionStartRadius = 1.5f;
    public MissionPoint[] missionPoints;
    public Cargo cargo;

    internal Pose GetDroneGroundPose()
    {
        const float distanceFromPlayer = 2f;
        const float rayHeight = 3f;
        const float rayLength = 23f;
        var heading = Quaternion.Euler(0f, playerSpawn.eulerAngles.y, 0f);
        var point = playerSpawn.position + heading * Vector3.forward * distanceFromPlayer;
        var hits = Physics.RaycastAll(point + Vector3.up * rayHeight, Vector3.down, rayLength,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var scene = gameObject.scene;
        float nearest = float.PositiveInfinity;
        foreach (var hit in hits)
        {
            if (hit.distance >= nearest || hit.collider.gameObject.scene != scene) continue;
            nearest = hit.distance;
            point.y = hit.point.y;
        }
        if (float.IsPositiveInfinity(nearest))
            throw new System.InvalidOperationException("No ground two meters in front of PlayerSpawn in " + scene.path);
        return new Pose(point, heading);
    }
}
