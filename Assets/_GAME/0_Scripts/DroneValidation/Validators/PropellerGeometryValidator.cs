using System.Collections.Generic;
using UnityEngine;

public sealed class PropellerGeometryValidator
{
    private readonly Clean_AssemblySystem _assembly;
    private readonly IPartConfigRepository _configs;

    private sealed class ShapeSet
    {
        public PartDomainState Part;
        public DronePartView View;
        public readonly List<Collider> Shapes = new();
    }

    public PropellerGeometryValidator(Clean_AssemblySystem assembly, IPartConfigRepository configs)
    {
        _assembly = assembly;
        _configs = configs;
    }

    public ValidationGroupResult Validate(DroneValidationContext context)
    {
        var result = new ValidationGroupResult { GroupName = "Геометрия", Score = 100 };
        var temporary = new List<GameObject>();
        Mesh diskMesh = null;
        try
        {
            var parts = new List<ShapeSet>();
            foreach (var part in context.Parts)
            {
                var view = _assembly.GetViewById(part.InstanceId);
                if (view == null) continue;
                parts.Add(new ShapeSet { Part = part, View = view });
            }

            // Rotors use their entire swept disk, regardless of the visible blade angle.
            foreach (var part in parts)
            {
                if (part.Part.Type != PartType.Propeller) continue;
                if (diskMesh == null) diskMesh = FlightDamage.CreateDiskMesh();
                var geometry = OwnGeometry(part.View, out bool found);
                if (!found)
                {
                    Error(result, "Не удалось определить геометрию: " + Title(part.Part));
                    continue;
                }
                float radius = Mathf.Max(0.006f, Mathf.Max(
                    Mathf.Max(Mathf.Abs(geometry.min.x), Mathf.Abs(geometry.max.x)),
                    Mathf.Max(Mathf.Abs(geometry.min.z), Mathf.Abs(geometry.max.z))));
                var node = TemporaryNode(part.View.transform, temporary);
                node.localPosition = Vector3.up * geometry.center.y;
                node.localScale = FlightDamage.PropellerDiskScale *
                    new Vector3(radius, Mathf.Max(0.004f, geometry.size.y), radius);
                node.SetParent(null, true);
                var shape = node.gameObject.AddComponent<MeshCollider>();
                shape.convex = true;
                shape.sharedMesh = diskMesh;
                part.Shapes.Add(shape);
            }

            foreach (var part in parts)
            {
                if (part.Part.Type == PartType.Propeller) continue;
                foreach (var shape in part.View.GetComponentsInChildren<Collider>())
                    if (shape.enabled && !shape.isTrigger &&
                        shape.GetComponentInParent<DronePartView>() == part.View)
                        part.Shapes.Add(shape);

                // Some visual parts have no physical collider in the assembly scene.
                if (part.Shapes.Count > 0) continue;
                foreach (var filter in part.View.GetComponentsInChildren<MeshFilter>())
                {
                    if (!IsOwnVisibleMesh(part.View, filter)) continue;
                    var node = TemporaryNode(filter.transform, temporary);
                    node.SetParent(null, true);
                    var shape = node.gameObject.AddComponent<MeshCollider>();
                    shape.sharedMesh = filter.sharedMesh;
                    part.Shapes.Add(shape);
                }
            }

            // Query shapes must be active. This method never yields, and finally disables them
            // before the next simulation step, so they cannot push assembly parts or fire triggers.
            foreach (var node in temporary) node.SetActive(true);
            Physics.SyncTransforms();

            for (int i = 0; i < parts.Count; i++)
            {
                var rotor = parts[i];
                if (rotor.Part.Type != PartType.Propeller) continue;
                for (int j = 0; j < parts.Count; j++)
                {
                    var other = parts[j];
                    if (i == j || (other.Part.Type == PartType.Propeller && j < i)) continue;
                    // The hub is mounted inside its motor. This is an intentional socket overlap.
                    if (other.Part.Type == PartType.Motor &&
                        rotor.Part.AttachedPartInstanceId == other.Part.InstanceId) continue;
                    if (Intersects(rotor.Shapes, other.Shapes))
                    {
                        result.GeometryCollisions.Add((rotor.Part.InstanceId, other.Part.InstanceId));
                        Error(result, Title(rotor.Part) + " пересекается с деталью «" + Title(other.Part) + "».");
                    }
                }
            }
        }
        finally
        {
            foreach (var node in temporary)
            {
                node.SetActive(false);
                Object.Destroy(node);
            }
            if (diskMesh != null) Object.Destroy(diskMesh);
        }

        if (result.IsPassed)
            result.Messages.Add(new ValidationMessage(ValidationSeverity.Info,
                "Пересечений пропеллеров с другими деталями не обнаружено."));
        return result;
    }

    private string Title(PartDomainState part) => PartInfoText.Title(_configs.Get(part.PartId));

    private static void Error(ValidationGroupResult result, string message)
    {
        result.Score = 0;
        result.Messages.Add(new ValidationMessage(ValidationSeverity.Error, message));
    }

    private static Transform TemporaryNode(Transform parent, List<GameObject> temporary)
    {
        var node = new GameObject("Validation collision shape");
        node.SetActive(false);
        node.transform.SetParent(parent, false);
        temporary.Add(node);
        return node.transform;
    }

    private static bool IsOwnVisibleMesh(DronePartView owner, MeshFilter filter)
    {
        return filter.sharedMesh != null && filter.GetComponentInParent<DronePartView>() == owner &&
            filter.TryGetComponent<Renderer>(out var renderer) &&
            owner.IsGeometryRendererEnabled(renderer) && filter.gameObject.activeInHierarchy;
    }

    private static Bounds OwnGeometry(DronePartView view, out bool found)
    {
        var result = new Bounds();
        found = false;
        foreach (var filter in view.GetComponentsInChildren<MeshFilter>())
        {
            if (!IsOwnVisibleMesh(view, filter)) continue;
            var bounds = MountingBounds.Transform(filter.sharedMesh.bounds,
                view.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix);
            if (found) result.Encapsulate(bounds);
            else result = bounds;
            found = true;
        }
        return result;
    }

    private static bool Intersects(List<Collider> first, List<Collider> second)
    {
        foreach (var a in first)
        foreach (var b in second)
        {
            if (!a.bounds.Intersects(b.bounds)) continue;
            if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                b, b.transform.position, b.transform.rotation, out _, out float distance) &&
                distance > 0.0005f)
                return true;
        }
        return false;
    }
}
