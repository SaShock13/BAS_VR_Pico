using UnityEngine;

// Marker survives assembly saves because it belongs to the part prefab.
public sealed class WinchMount : MonoBehaviour
{
    public Vector3 CableExit = new Vector3(0f, -0.025f, 0f);
    public Material CableMaterial;
    public bool RigidCapture;
    [Min(.03f)] public float RigidReach = .05f;
}
