using UnityEngine;
using UnityEngine.UI;

/// <summary>Static clarity target; geometry is rebuilt only when the UI is dirtied.</summary>
public sealed class HeadsetFitTarget : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        var center = rect.center;
        float radius = Mathf.Min(rect.width, rect.height) * .46f;
        for (int ring = 1; ring <= 4; ring++)
        {
            float r = radius * ring / 4;
            for (int segment = 0; segment < 96; segment++)
            {
                float a = segment * Mathf.PI * 2 / 96;
                float b = (segment + 1) * Mathf.PI * 2 / 96;
                AddQuad(mesh, center + Direction(a) * (r - 1.2f), center + Direction(a) * (r + 1.2f),
                    center + Direction(b) * (r + 1.2f), center + Direction(b) * (r - 1.2f));
            }
        }
        AddQuad(mesh, center + new Vector2(-radius, -1), center + new Vector2(-radius, 1),
            center + new Vector2(radius, 1), center + new Vector2(radius, -1));
        AddQuad(mesh, center + new Vector2(-1, -radius), center + new Vector2(-1, radius),
            center + new Vector2(1, radius), center + new Vector2(1, -radius));
    }

    private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

    private void AddQuad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        int index = mesh.currentVertCount;
        mesh.AddVert(a, color, Vector2.zero);
        mesh.AddVert(b, color, Vector2.zero);
        mesh.AddVert(c, color, Vector2.zero);
        mesh.AddVert(d, color, Vector2.zero);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
