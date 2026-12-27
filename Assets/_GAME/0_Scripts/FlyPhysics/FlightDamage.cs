using System;
using System.Collections.Generic;
using UnityEngine;

// One receiver for the drone's compound collider. Part bindings live only for this flight.
public sealed class FlightDamage : MonoBehaviour
{
    internal const float PropellerDiskScale = 0.9f;
    private const double GuardBreakGraceSeconds = 0.25;
    private sealed class Part
    {
        public readonly Transform Root;
        public readonly PartType Type;
        public readonly List<Collider> Shapes = new();
        public Part Guard;
        public double BrokenAt = double.PositiveInfinity;
        public Bounds Geometry;

        public Part(Transform root, PartType type)
        {
            Root = root;
            Type = type;
        }
    }

    private readonly Dictionary<Collider, Part> _parts = new();
    private readonly List<Collider> _droneShapes = new();
    private Rigidbody _body;
    private FlightDamageRules _rules;
    private Action<string> _onCrash;
    private Mesh _disk;
    private bool _crashed;

    public void Disarm() => _crashed = true;

    public void Initialize(Rigidbody body, FlightDamageRules rules, Action<string> onCrash,
        IReadOnlyList<DronePartView> views, Clean_AssemblySystem assembly)
    {
        _body = body;
        _rules = rules;
        _onCrash = onCrash;
        _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var owners = new Dictionary<Transform, Part>();
        var rotors = new List<Part>();
        var guards = new List<Part>();
        foreach (var view in views)
        {
            var state = assembly.GetPartDomainState(view.InstanceId);
            if (state == null) continue;
            var part = new Part(view.transform, state.Type);
            owners.Add(part.Root, part);
            if (part.Type == PartType.Propeller) rotors.Add(part);
            if (part.Type == PartType.PropellerCover) guards.Add(part);
        }

        foreach (var shape in GetComponentsInChildren<Collider>())
        {
            if (!shape.enabled || shape.isTrigger || shape.attachedRigidbody != body) continue;
            var owner = FindOwner(shape.transform, owners);
            if (owner == null)
            {
                _droneShapes.Add(shape);
                continue;
            }
            if (owner.Type == PartType.Propeller)
            {
                shape.enabled = false;
                continue;
            }
            Register(shape, owner);
        }

        foreach (var guard in guards)
            guard.Geometry = GetGeometry(guard.Root, transform, owners);
        foreach (var rotor in rotors)
        {
            var geometry = GetGeometry(rotor.Root, rotor.Root, owners);
            float radius = Mathf.Max(0.006f, Mathf.Max(
                Mathf.Max(Mathf.Abs(geometry.min.x), Mathf.Abs(geometry.max.x)),
                Mathf.Max(Mathf.Abs(geometry.min.z), Mathf.Abs(geometry.max.z))));
            var disk = new GameObject("Propeller collision disk").transform;
            disk.gameObject.layer = rotor.Root.gameObject.layer;
            disk.SetParent(rotor.Root, false);
            disk.localPosition = Vector3.up * geometry.center.y;
            disk.localScale = PropellerDiskScale * new Vector3(radius, Mathf.Max(0.004f, geometry.size.y), radius);
            var shape = disk.gameObject.AddComponent<MeshCollider>();
            shape.convex = true;
            if (_disk == null) _disk = CreateDiskMesh();
            shape.sharedMesh = _disk;
            Register(shape, rotor);

            var hub = transform.InverseTransformPoint(disk.position);
            float nearest = float.PositiveInfinity;
            foreach (var guard in guards)
            {
                if (guard.Shapes.Count == 0) continue;
                var bounds = guard.Geometry;
                var offset = hub - bounds.center;
                if (Mathf.Abs(offset.x) > bounds.extents.x || Mathf.Abs(offset.z) > bounds.extents.z ||
                    Mathf.Abs(offset.y) > bounds.extents.y + radius * 0.35f ||
                    offset.sqrMagnitude >= nearest) continue;
                nearest = offset.sqrMagnitude;
                rotor.Guard = guard;
            }
        }
    }

    private void Register(Collider shape, Part owner)
    {
        _parts.Add(shape, owner);
        _droneShapes.Add(shape);
        owner.Shapes.Add(shape);
    }

    private static Part FindOwner(Transform node, Dictionary<Transform, Part> owners)
    {
        for (; node != null; node = node.parent)
            if (owners.TryGetValue(node, out var owner)) return owner;
        return null;
    }

    private static Bounds GetGeometry(Transform root, Transform space, Dictionary<Transform, Part> owners)
    {
        var result = new Bounds(space.InverseTransformPoint(root.position), Vector3.zero);
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null || FindOwner(filter.transform, owners).Root != root) continue;
            var bounds = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                result.Encapsulate(space.InverseTransformPoint(filter.transform.TransformPoint(corner)));
            }
        }
        return result;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (_body == null || _crashed) return;
        float impulsePerMass = collision.impulse.magnitude / _body.mass;
        var velocity = collision.relativeVelocity;
        // Ignore the solver's separating impulse on resting or initially overlapping shapes.
        if (velocity.sqrMagnitude < 0.25f) return;
        double now = Time.fixedTimeAsDouble;
        Part failedRotor = null;
        bool frameFailed = false;
        for (int i = 0; i < collision.contactCount; i++)
        {
            var contact = collision.GetContact(i);
            var shape = contact.thisCollider;
            if (shape == null || shape.attachedRigidbody != _body) continue;
            _parts.TryGetValue(shape, out var part);
            if (part?.Type == PartType.Propeller && part.Guard != null)
            {
                var guard = part.Guard;
                if (double.IsPositiveInfinity(guard.BrokenAt))
                    part = guard;
                else if (now - guard.BrokenAt <= GuardBreakGraceSeconds)
                    continue;
            }
            var type = part?.Type ?? PartType.Body;
            // A glancing hit on a rotor can transfer little of the drone's total momentum.
            float impact = Mathf.Max(impulsePerMass, Mathf.Abs(Vector3.Dot(velocity, contact.normal)));
            if (impact < _rules.Threshold(type)) continue;

            switch (type)
            {
                case PartType.PropellerCover:
                    if (double.IsPositiveInfinity(part.BrokenAt)) Detach(part, now);
                    break;
                case PartType.Propeller:
                    failedRotor = part;
                    break;
                default:
                    frameFailed = true;
                    break;
            }
        }

        if (failedRotor == null && !frameFailed) return;
        _crashed = true;
        if (failedRotor != null) Detach(failedRotor, now);
        _onCrash(failedRotor != null ? "Пропеллер сорван" : "Дрон повреждён при ударе");
    }

    private void Detach(Part part, double now)
    {
        part.BrokenAt = now;
        var velocity = _body.GetPointVelocity(part.Root.position);
        part.Root.SetParent(null, true);
        var debris = part.Root.gameObject.AddComponent<Rigidbody>();
        debris.mass = 0.025f;
        debris.linearVelocity = velocity;
        debris.angularVelocity = _body.angularVelocity;
        foreach (var shape in part.Shapes)
        foreach (var other in _droneShapes)
            if (other != shape && other.attachedRigidbody == _body) Physics.IgnoreCollision(shape, other);
    }

    internal static Mesh CreateDiskMesh()
    {
        const int sides = 16;
        var vertices = new Vector3[sides * 2];
        var triangles = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            vertices[i] = new Vector3(Mathf.Cos(angle), -0.5f, Mathf.Sin(angle));
            vertices[i + sides] = vertices[i] + Vector3.up;
            int next = (i + 1) % sides;
            triangles.AddRange(new[] { i, i + sides, next + sides, i, next + sides, next });
            if (i > 0 && i < sides - 1)
                triangles.AddRange(new[] { 0, i, next, sides, next + sides, i + sides });
        }
        return new Mesh { name = "Flight propeller disk", vertices = vertices, triangles = triangles.ToArray() };
    }

    private void OnDestroy()
    {
        if (_disk != null) Destroy(_disk);
    }
}
