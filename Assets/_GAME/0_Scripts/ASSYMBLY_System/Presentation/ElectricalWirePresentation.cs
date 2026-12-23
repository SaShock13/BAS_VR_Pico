using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Zenject;

public sealed class ElectricalWirePresentation : IInitializable, IDisposable
{
    private const float RayLength = .30f;
    private readonly Clean_AssemblySystem _assembly;
    private readonly PartViewRegistry _parts;
    private readonly IEventBus _bus;
    private readonly Scene _scene;
    private readonly ElectricalWireRouting _routing;
    private readonly List<IDisposable> _subscriptions = new();
    private readonly Dictionary<(string, string), ElectricalCableTube> _cables = new();
    private readonly List<(string, string)> _removed = new();
    private readonly HashSet<(string, string)> _visible = new();
    private readonly HashSet<string> _coveredDrones = new();
    private readonly Dictionary<Color32, Material> _cableColors = new();
    private bool _hideInteriorWiresInFlight;
    private Transform _root;
    private Material _wireMaterial;
    private Material _cableMaterial;
    private Material _markerMaterial;
    private ElectricalCableTube _preview;
    private LineRenderer _guide;
    private LineRenderer _marker;
    private LineRenderer _freePlug;

    public IEnumerable<Renderer> GetPhotoRenderers(string droneId)
    {
        foreach (var pair in _cables)
            if (pair.Value != null && _assembly.TryGetDroneForPart(pair.Key.Item1, out var a) &&
                a.InstanceId == droneId && _assembly.TryGetDroneForPart(pair.Key.Item2, out var b) && b.InstanceId == droneId)
                foreach (var renderer in pair.Value.GetComponentsInChildren<MeshRenderer>()) yield return renderer;
    }

    public ElectricalWirePresentation(Clean_AssemblySystem assembly, PartViewRegistry parts, IEventBus bus,
        IPartConfigRepository configs, Scene scene)
    {
        _assembly = assembly;
        _parts = parts;
        _bus = bus;
        _scene = scene;
        _routing = new ElectricalWireRouting(assembly, configs);
    }

    public void Initialize()
    {
        _subscriptions.Add(_bus.Subscribe<ElectricalWiringChangedEvent>(_ => Refresh(rebuildExisting: false)));
        _subscriptions.Add(_bus.Subscribe<DronesRebuiltEvent>(_ => Refresh()));
        _subscriptions.Add(_bus.Subscribe<PartTransformChangedEvent>(change =>
        {
            if (_parts.TryGet(change.instanceId, out var part))
                Refresh(movedPart: part);
        }));
        _subscriptions.Add(_bus.Subscribe<AssemblyGeometryChangedEvent>(_ => Refresh()));
    }

    public void PrepareForFlight()
    {
        _hideInteriorWiresInFlight = true;
        if (_cables.Count > 0) Refresh();
    }

    private void EnsureRoot()
    {
        if (_root != null) return;
        var go = new GameObject("Electrical wires");
        SceneManager.MoveGameObjectToScene(go, _scene);
        _root = go.transform;
        _wireMaterial = Resources.Load<Material>("Materials/ElectricalWire");
        _cableMaterial = Resources.Load<Material>("Materials/ElectricalCableTube") ?? _wireMaterial;
        _markerMaterial = Resources.Load<Material>("Materials/GreenTrtansparent");
    }

    private ElectricalCableTube CreateCable(string name, Material material = null, bool dynamic = false)
    {
        EnsureRoot();
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        var cable = go.AddComponent<ElectricalCableTube>();
        cable.Initialize(material != null ? material : _cableMaterial, dynamic);
        return cable;
    }

    private Material MaterialForConnection(DronePartView a, DronePartView b)
    {
        _assembly.TryGetPartDomainState(a.InstanceId, out var first);
        _assembly.TryGetPartDomainState(b.InstanceId, out var second);
        var color = ConnectionColor(first?.Type, second?.Type);
        if (_cableColors.TryGetValue(color, out var material)) return material;
        EnsureRoot();
        material = new Material(_cableMaterial);
        material.SetColor("_BaseColor", color);
        _cableColors.Add(color, material);
        return material;
    }

    private static Color32 ConnectionColor(PartType? a, PartType? b)
    {
        if (a == PartType.Battery || b == PartType.Battery) return new Color32(190, 43, 36, 255);
        if (a == PartType.Motor || b == PartType.Motor) return new Color32(220, 167, 44, 255);
        if (a == PartType.Camera || b == PartType.Camera) return new Color32(202, 94, 158, 255);
        if (a == PartType.VideoAntenna || b == PartType.VideoAntenna) return new Color32(49, 184, 181, 255);
        if (a == PartType.VideoUnit || b == PartType.VideoUnit) return new Color32(52, 148, 207, 255);
        if (a is PartType.RadioAntenna or PartType.Antenna || b is PartType.RadioAntenna or PartType.Antenna)
            return new Color32(151, 185, 68, 255);
        if (a is PartType.RadioReceiver or PartType.RadioReceiverWithAntenna ||
            b is PartType.RadioReceiver or PartType.RadioReceiverWithAntenna)
            return new Color32(69, 166, 87, 255);
        if (a == PartType.GpsModule || b == PartType.GpsModule) return new Color32(132, 90, 177, 255);
        if (a == PartType.Esc || b == PartType.Esc) return new Color32(224, 97, 38, 255);
        return new Color32(128, 132, 140, 255);
    }

    private LineRenderer CreateLine(string name, float width, int points, bool marker = false)
    {
        EnsureRoot();
        var go = new GameObject(name);
        go.transform.SetParent(_root, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = marker ? _markerMaterial : _wireMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = LightProbeUsage.Off;
        line.reflectionProbeUsage = ReflectionProbeUsage.Off;
        line.useWorldSpace = false;
        line.widthMultiplier = width;
        line.positionCount = points;
        return line;
    }

    public static Vector3 Center(DronePartView part) => part.HasMountingBounds
        ? part.transform.TransformPoint(part.LocalMountingBounds.center)
        : part.transform.position;

    public static Vector3 GetRayTip(Transform origin) => origin.position + origin.forward * RayLength;

    private static void DrawCable(LineRenderer line, Vector3 a, Vector3 b, Vector3 offset)
    {
        var space = line.transform;
        for (int i = 0; i < line.positionCount; i++)
        {
            float t = (float)i / (line.positionCount - 1);
            var point = Vector3.Lerp(a, b, t) + offset * (4f * t * (1f - t));
            line.SetPosition(i, space.InverseTransformPoint(point));
        }
    }

    private void Refresh(bool rebuildExisting = true, DronePartView movedPart = null)
    {
        _coveredDrones.Clear();
        if (_hideInteriorWiresInFlight)
        {
            foreach (var go in _parts.GetAllGOs())
                if (go != null && go.TryGetComponent<DronePartView>(out var view) &&
                    _assembly.TryGetPartDomainState(view.InstanceId, out var part) &&
                    part.Type == PartType.Body && part.LifecycleState == PartLifecycleState.Installed &&
                    part.DroneId != null)
                    _coveredDrones.Add(part.DroneId);
        }

        _visible.Clear();
        foreach (var wire in _assembly.ElectricalWires)
        {
            if (!_parts.TryGet(wire.A.PartId, out var a) || !_parts.TryGet(wire.B.PartId, out var b))
                continue;
            if (_coveredDrones.Count > 0 &&
                _assembly.TryGetPartDomainState(a.InstanceId, out var first) &&
                _assembly.TryGetPartDomainState(b.InstanceId, out var second) &&
                first.DroneId == second.DroneId && _coveredDrones.Contains(first.DroneId) &&
                !_routing.UsesArm(first, second))
                continue;

            var key = (wire.A.PartId, wire.B.PartId);
            _visible.Add(key);
            bool existing = _cables.TryGetValue(key, out var cable) && cable != null;
            if (existing && !rebuildExisting) continue;
            if (existing && movedPart != null && !AffectsRoute(movedPart, a, b)) continue;
            if (!existing)
                _cables[key] = cable = CreateCable("Connected wire", MaterialForConnection(a, b));
            var frame = GetFrame(a, b);
            var parent = frame != null ? frame.transform : _root;
            if (cable.transform.parent != parent) cable.transform.SetParent(parent, false);
            _routing.BuildPath(cable, a, b, wire, frame);
            cable.Draw(force: true);
        }

        _removed.Clear();
        foreach (var entry in _cables)
            if (!_visible.Contains(entry.Key))
            {
                if (entry.Value != null) UnityEngine.Object.Destroy(entry.Value.gameObject);
                _removed.Add(entry.Key);
            }
        foreach (var key in _removed) _cables.Remove(key);
    }

    private DronePartView GetFrame(DronePartView a, DronePartView b) =>
        _assembly.TryGetDroneForPart(a.InstanceId, out var first) &&
        _assembly.TryGetDroneForPart(b.InstanceId, out var second) && first == second
            ? _assembly.GetViewById(first.InstanceId) : null;

    private bool AffectsRoute(DronePartView moved, DronePartView a, DronePartView b)
    {
        if (a.transform.IsChildOf(moved.transform) || b.transform.IsChildOf(moved.transform)) return true;
        // A plate in the same frame can support a wire even when neither endpoint is mounted on it.
        return _assembly.TryGetPartDomainState(moved.InstanceId, out var state) &&
            state.Type is (PartType.BottomPlate or PartType.TopPlate or PartType.UnderPlate) &&
            _assembly.TryGetDroneForPart(moved.InstanceId, out var drone) &&
            _assembly.TryGetDroneForPart(a.InstanceId, out var first) && first == drone;
    }

    internal Vector3 PreviewTargetPosition(DronePartView source, string sourcePort,
        DronePartView target, string targetPort, Vector3 tip)
    {
        ResolvePreview(source, sourcePort, target, targetPort, tip, out _, out var end);
        return end.Position;
    }

    private void ResolvePreview(DronePartView source, string sourcePort, DronePartView target, string targetPort,
        Vector3 tip, out ElectricalConnectorPose from, out ElectricalConnectorPose to)
    {
        if (source != null && target != null)
        {
            _routing.ResolvePair(source, target, sourcePort, targetPort, GetFrame(source, target), out from, out to);
            return;
        }
        from = source != null ? ElectricalConnectorPose.Resolve(source, sourcePort, tip) : default;
        to = target != null ? ElectricalConnectorPose.Resolve(target, targetPort, tip) : default;
    }

    public void ShowPreview(Transform hand, DronePartView source, string sourcePort,
        DronePartView target, string targetPort)
    {
        if (_preview == null)
        {
            _preview = CreateCable("Wire preview", dynamic: true);
            _guide = CreateLine("30 cm wire guide", .0015f, 2, true);
            _marker = CreatePlug("Connection target", .00175f, .014f, true);
            _freePlug = CreatePlug("Free connector", .00125f, .0075f, false);
        }

        Vector3 end = GetRayTip(hand);
        _guide.enabled = true;
        DrawCable(_guide, hand.position, end, Vector3.zero);
        _freePlug.enabled = true;
        _freePlug.transform.SetPositionAndRotation(end, hand.rotation);
        ResolvePreview(source, sourcePort, target, targetPort, end, out var sourcePose, out var targetPose);
        Vector3 start = source != null ? sourcePose.Lead : end + Vector3.down * .075f;
        Vector3 sag = source != null ? Vector3.down * Mathf.Min(.07f, Vector3.Distance(start, end) * .2f)
            : hand.right * .025f;
        if (source == null)
            _preview.SetCurve(start, end, sag, 9);
        else
        {
            _preview.SetPointCount(10);
            _preview.SetPoint(0, sourcePose.Position);
            for (int i = 0; i < 9; i++)
            {
                float t = i / 8f;
                _preview.SetPoint(i + 1, Vector3.Lerp(start, end, t) + sag * (4f * t * (1f - t)));
            }
        }
        _preview.Draw();
        _marker.enabled = target != null;
        if (target != null)
            _marker.transform.SetPositionAndRotation(targetPose.Position + targetPose.Direction * .004f, hand.rotation);
    }

    private LineRenderer CreatePlug(string name, float width, float scale, bool marker)
    {
        var line = CreateLine(name, width, 13, marker);
        line.SetPositions(new[]
        {
            new Vector3(0, -.85f), new Vector3(0, -.43f), new Vector3(-.43f, -.43f),
            new Vector3(-.43f, .23f), new Vector3(-.23f, .23f), new Vector3(-.23f, .58f),
            new Vector3(-.23f, .23f), new Vector3(.23f, .23f), new Vector3(.23f, .58f),
            new Vector3(.23f, .23f), new Vector3(.43f, .23f), new Vector3(.43f, -.43f),
            new Vector3(0, -.43f)
        });
        line.transform.localScale = Vector3.one * scale;
        return line;
    }

    public void HidePreview()
    {
        if (_preview == null) return;
        _preview.Hide();
        _guide.enabled = false;
        _marker.enabled = false;
        _freePlug.enabled = false;
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions) subscription.Dispose();
        foreach (var cable in _cables.Values)
            if (cable != null) UnityEngine.Object.Destroy(cable.gameObject);
        foreach (var material in _cableColors.Values) UnityEngine.Object.Destroy(material);
        if (_root != null) UnityEngine.Object.Destroy(_root.gameObject);
    }
}
