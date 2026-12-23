using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("Drone/Electrical Wire Anchor")]
public sealed class ElectricalWireAnchor : MonoBehaviour
{
    [SerializeField, Tooltip("Use the anchor's blue Z axis as the direction out of the connector.")]
    private bool useForwardForCableExit;

    internal string PortId { get; set; }
    internal bool UseForwardForCableExit => useForwardForCableExit;
}
