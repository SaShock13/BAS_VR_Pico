using UnityEngine;

// +Z is the nose. Quintic blending is C2 continuous at each control section.
public static class BodyShapeMath
{
    public static void ScaleAt(float t, BodyCustomizationState state, out Vector3 scale, out Vector3 derivative)
    {
        if (t <= .15f) { scale = state.TailScale; derivative = Vector3.zero; return; }
        if (t >= .85f) { scale = state.NoseScale; derivative = Vector3.zero; return; }
        var from = t < .5f ? state.TailScale : state.MiddleScale;
        var to = t < .5f ? state.MiddleScale : state.NoseScale;
        float u = (t - (t < .5f ? .15f : .5f)) / .35f;
        float q = u * u * u * (10f + u * (-15f + 6f * u));
        float dq = 30f * u * u * (u - 1f) * (u - 1f) / .35f;
        scale = Vector3.LerpUnclamped(from, to, q);
        derivative = (to - from) * dq;
    }

    // Integrate the positive longitudinal scale, rather than multiplying z by a varying
    // scale. This preserves order of cross-sections even at opposite slider extremes.
    public static float LongitudinalIntegral(float t, BodyCustomizationState state)
    {
        t = Mathf.Clamp01(t);
        float value = Mathf.Min(t, .15f) * state.TailScale.z;
        if (t > .15f) value += BlendIntegral(Mathf.Min((t - .15f) / .35f, 1f), state.TailScale.z, state.MiddleScale.z) * .35f;
        if (t > .5f) value += BlendIntegral(Mathf.Min((t - .5f) / .35f, 1f), state.MiddleScale.z, state.NoseScale.z) * .35f;
        if (t > .85f) value += (t - .85f) * state.NoseScale.z;
        return value;
    }

    private static float BlendIntegral(float u, float from, float to)
    {
        float u2 = u * u, u4 = u2 * u2;
        return from * u + (to - from) * u4 * (2.5f - 3f * u + u2);
    }

    public static Vector3 Deform(Vector3 point, Bounds bounds, BodyCustomizationState state,
        out Vector3 scale, out Vector2 shear)
        => Deform(point, bounds, state, LongitudinalIntegral(.5f, state), out scale, out shear);

    public static Vector3 Deform(Vector3 point, Bounds bounds, BodyCustomizationState state, float midpointIntegral,
        out Vector3 scale, out Vector2 shear)
    {
        float length = Mathf.Max(.0001f, bounds.size.z);
        float t = Mathf.Clamp01((point.z - bounds.min.z) / length);
        ScaleAt(t, state, out scale, out var derivative);
        var centered = point - bounds.center;
        shear = new Vector2(centered.x * derivative.x / length, centered.y * derivative.y / length);
        return new Vector3(bounds.center.x + centered.x * scale.x, bounds.center.y + centered.y * scale.y,
            bounds.center.z + length * (LongitudinalIntegral(t, state) - midpointIntegral));
    }

    public static Vector3 TransformNormal(Vector3 normal, Vector3 scale, Vector2 shear)
    {
        var n = new Vector3(normal.x / scale.x, normal.y / scale.y, 0);
        n.z = (normal.z - shear.x * n.x - shear.y * n.y) / scale.z;
        return n.normalized;
    }
}
