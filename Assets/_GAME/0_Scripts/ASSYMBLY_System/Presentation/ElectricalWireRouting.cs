using System.Collections.Generic;
using UnityEngine;

internal sealed class ElectricalWireRouting
{
    private const float CornerRadius = .002f;
    private const float MaxMountGapSquared = .045f * .045f;
    private readonly Clean_AssemblySystem _assembly;
    private readonly IPartConfigRepository _configs;
    private readonly List<Vector3> _points = new(24);
    private readonly List<ElectricalWireRoutePoint> _nodes = new();
    private readonly List<Vector3> _positions = new();
    private readonly Dictionary<ElectricalWireRoutePoint, int> _indices = new();
    private readonly List<List<int>> _edges = new();
    private readonly HashSet<DronePartView> _supports = new();
    private readonly List<int> _path = new();
    private readonly List<(float Distance, int Previous, bool Visited)> _search = new();

    private enum Route { Direct, Stack, PlateCenter, PlateAndArm, Arm, ThroughPlate }

    public ElectricalWireRouting(Clean_AssemblySystem assembly, IPartConfigRepository configs)
    {
        _assembly = assembly;
        _configs = configs;
    }

    public bool ResolvePair(DronePartView a, DronePartView b, string portA, string portB, DronePartView frame,
        out ElectricalConnectorPose start, out ElectricalConnectorPose end)
    {
        if (_assembly.TryGetPartDomainState(a.InstanceId, out var first) &&
            _assembly.TryGetPartDomainState(b.InstanceId, out var second) &&
            (Priority(first.Type) <= Priority(second.Type) ? SelectRoute(first, second) : SelectRoute(second, first)) == Route.Stack)
        {
            var anchorA = a.GetWireAnchor(portA);
            var anchorB = b.GetWireAnchor(portB);
            var controller = first.Type == PartType.FlyController ? a : b;
            var up = frame != null ? frame.transform.up : controller.transform.up;
            var side = StackSide(controller, frame, up, a, b, anchorA, anchorB);
            start = StackEndpoint(a, anchorA, side);
            end = StackEndpoint(b, anchorB, side);
            return true;
        }

        start = ElectricalConnectorPose.Resolve(a, portA, ElectricalWirePresentation.Center(b));
        end = ElectricalConnectorPose.Resolve(b, portB, ElectricalWirePresentation.Center(a));
        return false;
    }

    public void BuildPath(ElectricalCableTube cable, DronePartView a, DronePartView b,
        ElectricalWire wire, DronePartView frame)
    {
        bool stack = ResolvePair(a, b, wire.A.PortId, wire.B.PortId, frame, out var start, out var end);
        if (stack)
        {
            BuildStackPath(cable, start, end);
            return;
        }

        _points.Clear();
        Add(start.Position);
        Add(start.Lead);
        if (frame == null)
        {
            FinishPath(cable, end);
            return;
        }

        cable.SetPointCount(0);
        if (!_assembly.TryGetPartDomainState(a.InstanceId, out var first) ||
            !_assembly.TryGetPartDomainState(b.InstanceId, out var second)) return;
        var firstSupport = FindSupport(first);
        var secondSupport = FindSupport(second);
        if (firstSupport == null || secondSupport == null) return;
        var transition = PlateTransitionPrefix(first.Type, second.Type);
        BuildGraph(firstSupport, secondSupport, transition);
        int entry = AddAccess(firstSupport, start.Lead);
        int exit = AddAccess(secondSupport, end.Lead);
        if (entry < 0 || exit < 0) return;
        if (!FindShortestPath(entry, exit)) return;
        for (int i = _path.Count - 1; i >= 0; i--) Add(_positions[_path[i]]);
        FinishPath(cable, end);
    }

    private void FinishPath(ElectricalCableTube cable, ElectricalConnectorPose end)
    {
        Add(end.Lead);
        Add(end.Position);
        _points[_points.Count - 1] = end.Position;
        BuildRoundedPath(cable);
    }

    internal bool UsesArm(PartDomainState first, PartDomainState second)
    {
        if (Priority(first.Type) > Priority(second.Type))
            (first, second) = (second, first);
        return SelectRoute(first, second) is Route.Arm or Route.PlateAndArm;
    }

    private static int Priority(PartType type) => type switch
    {
        PartType.FlyController => 0,
        PartType.Esc or PartType.VideoUnit or PartType.RadioReceiver or PartType.RadioReceiverWithAntenna => 1,
        _ => 2
    };

    private Route SelectRoute(PartDomainState from, PartDomainState to)
    {
        if (from.Type == PartType.FlyController)
        {
            if (to.Type == PartType.Esc) return IsFourInOne(to) ? Route.Stack : Route.PlateAndArm;
            if (to.Type == PartType.Battery) return Route.ThroughPlate;
            if (to.Type is PartType.RadioReceiver or PartType.RadioReceiverWithAntenna or PartType.VideoUnit
                or PartType.Camera or PartType.GpsModule) return Route.PlateCenter;
        }

        if (from.Type == PartType.Esc && to.Type == PartType.Motor)
            return IsFourInOne(from) ? Route.PlateAndArm : Route.Arm;
        if (from.Type == PartType.VideoUnit && to.Type == PartType.VideoAntenna) return Route.ThroughPlate;
        if (from.Type == PartType.VideoUnit && to.Type == PartType.Camera) return Route.PlateCenter;
        if ((from.Type is PartType.RadioReceiver or PartType.RadioReceiverWithAntenna) &&
            (to.Type is PartType.RadioAntenna or PartType.Antenna)) return Route.PlateCenter;
        return Route.Direct;
    }

    private bool IsFourInOne(PartDomainState esc) => _configs.Get(esc.PartId).EscMotorChannels == 4;

    private DronePartView FindSupport(PartDomainState part)
    {
        for (int depth = 0; depth < 256; depth++)
        {
            var view = _assembly.GetViewById(part.InstanceId);
            if (view != null && view.WireRoutePoints.Length > 0) return view;
            if (part.Type is PartType.Arm or PartType.Rays or PartType.BottomPlate or PartType.TopPlate or PartType.UnderPlate)
                return null;
            var parent = part.AttachedPartInstanceId;
            if (string.IsNullOrEmpty(parent) || !_assembly.TryGetPartDomainState(parent, out part)) break;
        }
        return null;
    }

    private int AddAccess(DronePartView support, Vector3 position)
    {
        int first = -1, second = -1;
        Vector3 closest = default;
        float best = float.PositiveInfinity;
        foreach (var point in support.WireRoutePoints)
        {
            if (point == null || !_indices.TryGetValue(point, out int index)) continue;
            foreach (int next in _edges[index])
            {
                if (next >= _nodes.Count || _nodes[next].transform.parent != point.transform.parent) continue;
                var a = _positions[index];
                var span = _positions[next] - a;
                if (span.sqrMagnitude < .00000001f) continue;
                var projection = a + span * Mathf.Clamp01(Vector3.Dot(position - a, span) / span.sqrMagnitude);
                float distance = (projection - position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                first = index;
                second = next;
                closest = projection;
            }
        }
        if (first < 0) return -1;
        int access = _positions.Count;
        _positions.Add(closest);
        if (access == _edges.Count) _edges.Add(new List<int>(2));
        else _edges[access].Clear();
        Connect(access, first);
        Connect(access, second);
        // Two connectors on one track can use the section directly between them.
        for (int i = _nodes.Count; i < access; i++)
            if (_edges[i].Contains(first) && _edges[i].Contains(second)) Connect(access, i);
        return access;
    }

    private static string PlateTransitionPrefix(PartType first, PartType second)
    {
        if (first is PartType.RadioAntenna or PartType.Antenna || second is PartType.RadioAntenna or PartType.Antenna)
            return "Receiver ";
        if (first == PartType.VideoAntenna || second == PartType.VideoAntenna)
            return "Video ";
        return "Stack ";
    }

    private void BuildGraph(DronePartView first, DronePartView second, string transitionPrefix)
    {
        _nodes.Clear();
        _positions.Clear();
        _indices.Clear();
        _supports.Clear();
        AddSupportChain(first);
        AddSupportChain(second);
        for (int i = 0; i < _nodes.Count; i++)
            foreach (var link in _nodes[i].Links)
                if (link != null && _indices.TryGetValue(link, out int other)) Connect(i, other);

        foreach (var child in _supports)
        {
            if (!_assembly.TryGetPartDomainState(child.InstanceId, out var state) ||
                string.IsNullOrEmpty(state.AttachedPartInstanceId)) continue;
            var parent = _assembly.GetViewById(state.AttachedPartInstanceId);
            if (parent == null || !_supports.Contains(parent)) continue;
            if (state.Type == PartType.TopPlate &&
                _assembly.TryGetPartDomainState(parent.InstanceId, out var parentState) &&
                parentState.Type == PartType.BottomPlate)
            {
                bool connected = ConnectPlateLevels(parent, child, transitionPrefix);
                if (connected || transitionPrefix is "Video " or "Receiver ") continue;
            }
            foreach (var departure in parent.WireRoutePoints)
            {
                if (departure == null || departure.MountId != state.AttachedMountId ||
                    !_indices.TryGetValue(departure, out int from)) continue;
                foreach (var arrival in child.WireRoutePoints)
                {
                    if (arrival == null || !arrival.MountEntry || !_indices.TryGetValue(arrival, out int to)) continue;
                    if ((arrival.transform.position - departure.transform.position).sqrMagnitude <= MaxMountGapSquared)
                        Connect(from, to);
                }
            }
        }
    }

    private bool ConnectPlateLevels(DronePartView lower, DronePartView upper, string transitionPrefix)
    {
        bool connected = false;
        var up = lower.transform.up;
        const float lateralToleranceSquared = .0015f * .0015f;
        foreach (var bottom in lower.WireRoutePoints)
        {
            if (bottom == null || string.IsNullOrEmpty(bottom.VerticalLinkId) ||
                !_indices.TryGetValue(bottom, out int from)) continue;
            if (!bottom.VerticalLinkId.StartsWith(transitionPrefix, System.StringComparison.Ordinal))
                continue;
            foreach (var top in upper.WireRoutePoints)
            {
                if (top == null || top.VerticalLinkId != bottom.VerticalLinkId ||
                    !_indices.TryGetValue(top, out int to)) continue;
                var span = top.transform.position - bottom.transform.position;
                if (span.sqrMagnitude <= MaxMountGapSquared &&
                    Vector3.ProjectOnPlane(span, up).sqrMagnitude <= lateralToleranceSquared)
                {
                    Connect(from, to);
                    connected = true;
                }
            }
        }
        return connected;
    }

    private void AddSupportChain(DronePartView support)
    {
        while (support != null && _supports.Add(support))
        {
            foreach (var point in support.WireRoutePoints)
            {
                if (point == null || !point.isActiveAndEnabled || _indices.ContainsKey(point)) continue;
                int index = _nodes.Count;
                _indices.Add(point, index);
                _nodes.Add(point);
                _positions.Add(point.transform.position);
                if (index == _edges.Count) _edges.Add(new List<int>(4));
                else _edges[index].Clear();
            }

            if (!_assembly.TryGetPartDomainState(support.InstanceId, out var state) ||
                string.IsNullOrEmpty(state.AttachedPartInstanceId)) return;
            support = _assembly.GetViewById(state.AttachedPartInstanceId);
        }
    }

    private void Connect(int first, int second)
    {
        if (first == second) return;
        _edges[first].Add(second);
        _edges[second].Add(first);
    }

    private bool FindShortestPath(int start, int end)
    {
        _path.Clear();
        _search.Clear();
        for (int i = 0; i < _positions.Count; i++)
            _search.Add((float.PositiveInfinity, -1, false));
        _search[start] = (0, -1, false);

        while (true)
        {
            int index = -1;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < _search.Count; i++)
            {
                var candidate = _search[i];
                if (candidate.Visited || candidate.Distance >= distance) continue;
                index = i;
                distance = candidate.Distance;
            }
            if (index < 0) return false;
            if (index == end) break;
            _search[index] = (distance, _search[index].Previous, true);
            Vector3 position = _positions[index];
            foreach (var next in _edges[index])
            {
                if (_search[next].Visited) continue;
                float cost = distance + Vector3.Distance(position, _positions[next]);
                if (cost < _search[next].Distance) _search[next] = (cost, index, false);
            }
        }

        for (int i = end; i >= 0; i = _search[i].Previous) _path.Add(i);
        return true;
    }

    private void Add(Vector3 point)
    {
        const float minimumSegment = .0005f;
        int count = _points.Count;
        if (count > 0 && (_points[count - 1] - point).sqrMagnitude < minimumSegment * minimumSegment) return;
        if (count > 1)
        {
            var previous = (_points[count - 1] - _points[count - 2]).normalized;
            var next = (point - _points[count - 1]).normalized;
            if (Vector3.Dot(previous, next) > .9999f)
            {
                _points[count - 1] = point;
                return;
            }
        }
        _points.Add(point);
    }

    private void BuildRoundedPath(ElectricalCableTube cable)
    {
        int cornerCount = Mathf.Max(0, _points.Count - 2);
        cable.SetPointCount(2 + cornerCount * 4);
        int index = 0;
        cable.SetPoint(index++, _points[0]);
        for (int i = 1; i < _points.Count - 1; i++)
        {
            var corner = _points[i];
            var before = _points[i - 1] - corner;
            var after = _points[i + 1] - corner;
            float radius = Mathf.Min(CornerRadius, Mathf.Min(before.magnitude, after.magnitude) * .45f);
            if (i == 1 || i == _points.Count - 2) radius = Mathf.Min(radius, .001f);
            var entry = corner + before.normalized * radius;
            var exit = corner + after.normalized * radius;
            for (int j = 0; j <= 3; j++)
            {
                float t = j / 3f;
                var point = Vector3.Lerp(Vector3.Lerp(entry, corner, t), Vector3.Lerp(corner, exit, t), t);
                cable.SetPoint(index++, point);
            }
        }
        cable.SetPoint(index, _points[_points.Count - 1]);
    }

    private static Vector3 StackSide(DronePartView controller, DronePartView frame, Vector3 up,
        DronePartView a, DronePartView b, ElectricalWireAnchor anchorA, ElectricalWireAnchor anchorB)
    {
        var side = Vector3.zero;
        if (anchorA != null)
            side += Vector3.ProjectOnPlane(anchorA.transform.position - ElectricalWirePresentation.Center(a), up);
        if (anchorB != null)
            side += Vector3.ProjectOnPlane(anchorB.transform.position - ElectricalWirePresentation.Center(b), up);
        if (side.sqrMagnitude < .000001f && frame != null)
        {
            var cameraMount = frame.GetSocket("mount/Camera/0");
            if (cameraMount != null)
                side = Vector3.ProjectOnPlane(cameraMount.transform.position - ElectricalWirePresentation.Center(frame), up);
        }
        if (side.sqrMagnitude < .000001f)
            side = frame != null ? frame.transform.forward : controller.transform.forward;
        return side.normalized;
    }

    private static ElectricalConnectorPose StackEndpoint(DronePartView part, ElectricalWireAnchor selected, Vector3 side)
    {
        if (selected != null) return ElectricalConnectorPose.FromAnchor(part, selected);
        var center = ElectricalWirePresentation.Center(part);
        var edge = ElectricalConnectorPose.Automatic(part, center + side);
        var nearest = part.FindClosestWireAnchor(edge.Position);
        float edgeDepth = Vector3.Dot(edge.Position - center, side);
        return nearest != null && Vector3.Dot(nearest.transform.position - center, side) >= edgeDepth * .65f
            ? ElectricalConnectorPose.FromAnchor(part, nearest)
            : edge;
    }

    private static void BuildStackPath(ElectricalCableTube cable, ElectricalConnectorPose from, ElectricalConnectorPose to)
    {
        const int segments = 12;
        var start = from.Lead;
        var end = to.Lead;
        float extension = Mathf.Clamp(Vector3.Distance(start, end) * .65f, .004f, .012f);
        var controlA = start + from.Direction * extension;
        var controlB = end + to.Direction * extension;
        cable.SetPointCount(segments + 3);
        cable.SetPoint(0, from.Position);
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            var a = Vector3.Lerp(start, controlA, t);
            var b = Vector3.Lerp(controlA, controlB, t);
            var c = Vector3.Lerp(controlB, end, t);
            cable.SetPoint(i + 1, Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t));
        }
        cable.SetPoint(segments + 2, to.Position);
    }

}
