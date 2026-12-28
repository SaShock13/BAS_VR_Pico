using UnityEngine;

// Marker survives assembly saves because it belongs to the part prefab.
public sealed class WinchMount : MonoBehaviour
{
    public Vector3 CableExit = new Vector3(0f, -0.025f, 0f);
    public Material CableMaterial;
    public bool RigidCapture;
    [Min(.03f)] public float RigidReach = .05f;

    [Header("Moving winch hook")]
    public Transform HookVisual;
    public Transform HookCableAnchor;
    public Transform HookCargoAnchor;
    public BoxCollider HookCollider;

    [Header("Rigid three-jaw grabber")]
    public Transform RigidCargoAnchor;
    public Transform[] RigidJaws = new Transform[0];
    public float JawOpenAngle = 22f;
    public float JawClosedAngle;
    [Min(.02f)] public float JawTravelSeconds = .18f;
    [Min(.001f)] public float CaptureRadius = .008f;
}
