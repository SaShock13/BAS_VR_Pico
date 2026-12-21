using UnityEngine;

public sealed class MountingZoneView : MountPoint
{
    [SerializeField] private string _mountId = "zone/top";
    [SerializeField] private PartType[] _allowedTypes;
    [SerializeField, Tooltip("Motor socket served by this single ESC zone. Leave empty for general mounting zones.")]
    private string _motorSocketId;
    [SerializeField] private Vector2 _size = new Vector2(0.5f, 0.5f);
    [SerializeField, Min(0.001f)] private float _hoverHeight = 0.25f;
    [SerializeField, Min(0)] private float _hoverPadding = 0.05f;
    [SerializeField] private bool _allowLateralOverhang;

    public override string MountId => _mountId;
    public override PartType[] AcceptedTypes => _allowedTypes;
    public string MotorSocketId => _motorSocketId;
    private DronePartView _owner;
    public override DronePartView Owner => _owner;

    internal void Initialize(DronePartView owner) => _owner = owner;

    internal bool TryProject(DronePartView part, out Vector3 localPosition,
        out Bounds volume, out bool fits, out float distance)
    {
        var halfSize = _size * 0.5f;
        localPosition = default;
        volume = default;
        fits = false;
        distance = default;

        if (!part.HasMountingBounds) return false;

        // Test proximity at the underside so an off-center model pivot does not affect pickup.
        var heldMatrix = transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
        var heldCenter = heldMatrix.MultiplyPoint3x4(part.LocalMountingBounds.center);
        if (Mathf.Abs(heldCenter.x) > halfSize.x + _hoverPadding ||
            Mathf.Abs(heldCenter.z) > halfSize.y + _hoverPadding || heldCenter.y < 0) return false;
        var heldBounds = MountingBounds.Transform(part.LocalMountingBounds, heldMatrix);
        if (Mathf.Abs(heldBounds.min.y) > _hoverHeight) return false;

        var scale = transform.lossyScale;
        if (scale.x <= 0 || scale.y <= 0 || scale.z <= 0) return false;
        var partScale = part.transform.lossyScale;
        var relativeScale = new Vector3(partScale.x / scale.x, partScale.y / scale.y, partScale.z / scale.z);
        var geometry = MountingBounds.Transform(part.LocalMountingBounds, Matrix4x4.Scale(relativeScale));
        var target = heldMatrix.GetColumn(3);

        float minX = -halfSize.x - geometry.min.x;
        float maxX = halfSize.x - geometry.max.x;
        float minZ = -halfSize.y - geometry.min.z;
        float maxZ = halfSize.y - geometry.max.z;
        fits = (minX <= maxX || _allowLateralOverhang) && minZ <= maxZ;
        localPosition = new Vector3(
            minX <= maxX ? Mathf.Clamp(target.x, minX, maxX) : -geometry.center.x,
            -geometry.min.y,
            minZ <= maxZ ? Mathf.Clamp(target.z, minZ, maxZ) : -geometry.center.z);
        volume = new Bounds(localPosition + geometry.center, geometry.size);
        distance = (part.transform.position - transform.TransformPoint(localPosition)).sqrMagnitude;
        return true;
    }

    private void OnDrawGizmosSelected()
    {
        var previous = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(_size.x, 0, _size.y));
        Gizmos.matrix = previous;
    }
}
