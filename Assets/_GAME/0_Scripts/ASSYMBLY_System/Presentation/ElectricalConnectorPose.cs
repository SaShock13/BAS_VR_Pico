using UnityEngine;

internal readonly struct ElectricalConnectorPose
{
    private const float LeadLength = .003f;
    private const string Left = "auto/left";
    private const string Right = "auto/right";
    private const string Back = "auto/back";
    private const string Front = "auto/front";

    public readonly string PortId;
    public readonly Vector3 Position;
    public readonly Vector3 Direction;
    public Vector3 Lead => Position + Direction * LeadLength;

    private ElectricalConnectorPose(string portId, Vector3 position, Vector3 direction)
    {
        PortId = portId;
        Position = position;
        Direction = direction;
    }

    public static ElectricalConnectorPose Resolve(DronePartView part, string portId, Vector3 toward)
    {
        var anchor = part.GetWireAnchor(portId);
        if (anchor != null) return FromAnchor(part, anchor);
        var face = portId switch
        {
            Left => Vector3.left, Right => Vector3.right,
            Back => Vector3.back, Front => Vector3.forward,
            _ => Vector3.zero
        };
        if (face != Vector3.zero) return FromFace(part, face);
        return Select(part, toward);
    }

    public static ElectricalConnectorPose Select(DronePartView part, Vector3 toward)
    {
        var anchor = part.FindClosestWireAnchor(toward);
        return anchor != null ? FromAnchor(part, anchor) : Automatic(part, toward);
    }

    public static ElectricalConnectorPose Automatic(DronePartView part, Vector3 toward)
    {
        var direction = part.transform.InverseTransformPoint(toward) - part.LocalMountingBounds.center;
        return FromFace(part, NearestFace(direction));
    }

    public static ElectricalConnectorPose FromAnchor(DronePartView part, ElectricalWireAnchor anchor)
    {
        var position = anchor.transform.position;
        var normal = anchor.transform.forward;
        if (!anchor.UseForwardForCableExit)
        {
            var local = part.transform.InverseTransformPoint(position) - part.LocalMountingBounds.center;
            var extents = part.LocalMountingBounds.extents;
            local.x /= Mathf.Max(.0005f, extents.x);
            local.z /= Mathf.Max(.0005f, extents.z);
            normal = part.transform.TransformDirection(NearestFace(local));
        }
        return new ElectricalConnectorPose(anchor.PortId, position, normal);
    }

    private static Vector3 NearestFace(Vector3 direction) => Mathf.Abs(direction.x) >= Mathf.Abs(direction.z)
        ? Vector3.right * Mathf.Sign(direction.x) : Vector3.forward * Mathf.Sign(direction.z);

    private static ElectricalConnectorPose FromFace(DronePartView part, Vector3 face)
    {
        var portId = face.x < 0f ? Left : face.x > 0f ? Right : face.z < 0f ? Back : Front;
        var bounds = part.LocalMountingBounds;
        var local = part.HasMountingBounds ? bounds.center + Vector3.Scale(bounds.extents, face) : Vector3.zero;
        return new ElectricalConnectorPose(portId, part.transform.TransformPoint(local), part.transform.TransformDirection(face));
    }
}
