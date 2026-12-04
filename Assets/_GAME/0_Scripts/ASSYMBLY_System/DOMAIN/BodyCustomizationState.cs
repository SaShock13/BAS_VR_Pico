using System;
using UnityEngine;

public enum BodyEditMode { Scale, Move, Rotate }
public enum BodyEditRegion { Whole, Nose, Middle, Tail }

[Serializable]
public struct BodyCustomizationState
{
    public Vector3 Scale;
    public Vector3 Offset;
    public Vector3 EulerAngles;
    public Vector3 NoseScale;
    public Vector3 MiddleScale;
    public Vector3 TailScale;

    public static BodyCustomizationState Default => new BodyCustomizationState
    {
        Scale = Vector3.one, NoseScale = Vector3.one, MiddleScale = Vector3.one, TailScale = Vector3.one
    };

    public Vector3 RegionScale(BodyEditRegion region) => region == BodyEditRegion.Nose ? NoseScale :
        region == BodyEditRegion.Middle ? MiddleScale : region == BodyEditRegion.Tail ? TailScale : Scale;

    public void SetRegionScale(BodyEditRegion region, Vector3 scale)
    {
        switch (region)
        {
            case BodyEditRegion.Nose: NoseScale = scale; break;
            case BodyEditRegion.Middle: MiddleScale = scale; break;
            case BodyEditRegion.Tail: TailScale = scale; break;
            default: Scale = scale; break;
        }
    }

    public bool IsFinite => Finite(Scale) && Finite(Offset) && Finite(EulerAngles) &&
        Finite(NoseScale) && Finite(MiddleScale) && Finite(TailScale);

    public BodyCustomizationState Clamped()
    {
        var result = this;
        result.Scale = Clamp(Scale, .25f, 3f);
        result.NoseScale = Clamp(NoseScale, .5f, 2f);
        result.MiddleScale = Clamp(MiddleScale, .5f, 2f);
        result.TailScale = Clamp(TailScale, .5f, 2f);
        result.Offset = Clamp(Offset, -.25f, .25f);
        result.EulerAngles = new Vector3(Mathf.DeltaAngle(0, EulerAngles.x), Mathf.DeltaAngle(0, EulerAngles.y), Mathf.DeltaAngle(0, EulerAngles.z));
        return result;
    }

    public bool SameShape(BodyCustomizationState other) => NoseScale == other.NoseScale &&
        MiddleScale == other.MiddleScale && TailScale == other.TailScale;
    public bool Same(BodyCustomizationState other) => SameShape(other) && Scale == other.Scale &&
        Offset == other.Offset && Quaternion.Angle(Quaternion.Euler(EulerAngles), Quaternion.Euler(other.EulerAngles)) < .001f;
    private static Vector3 Clamp(Vector3 v, float min, float max) => new Vector3(Mathf.Clamp(v.x, min, max), Mathf.Clamp(v.y, min, max), Mathf.Clamp(v.z, min, max));
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
