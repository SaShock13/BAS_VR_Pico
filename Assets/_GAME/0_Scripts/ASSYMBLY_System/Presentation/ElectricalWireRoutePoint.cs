using System;
using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("Drone/Electrical Wire Route Point")]
public sealed class ElectricalWireRoutePoint : MonoBehaviour
{
    [SerializeField, Tooltip("Other points on the same supported cable path. Links work in both directions.")]
    private ElectricalWireRoutePoint[] links = Array.Empty<ElectricalWireRoutePoint>();
    [SerializeField, Tooltip("Mechanical mount ID for a transition to a directly attached part.")]
    private string mountId;
    [SerializeField, Tooltip("Allows a transition from the mount point on the parent plate.")]
    private bool mountEntry;
    [SerializeField, Tooltip("Matching IDs mark a vertical handoff between the lower and upper plate.")]
    private string verticalLinkId;

    internal ElectricalWireRoutePoint[] Links => links;
    internal string MountId => mountId;
    internal bool MountEntry => mountEntry;
    internal string VerticalLinkId => verticalLinkId;
}
