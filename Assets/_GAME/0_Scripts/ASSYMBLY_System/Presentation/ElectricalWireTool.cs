using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed class ElectricalWireTool : MonoBehaviour
{
    private const float Reach = .045f;
    private const float TargetRetention = .008f;
    private const float ScanInterval = .067f;

    private Clean_AssemblySystem _assembly;
    private PartViewRegistry _parts;
    private IEventBus _bus;
    private INotificationService _notifications;
    private ElectricalWirePresentation _presentation;
    private NearFarInteractor _left;
    private NearFarInteractor _right;
    private NearFarInteractor _hand;
    private IDisposable _toggle;
    private IDisposable _preflight;
    private DronePartView _source;
    private DronePartView _target;
    private string _sourcePort;
    private string _targetPort;
    private float _nextScan;
    private int _activationFrame;

    public void Configure(Clean_AssemblySystem assembly, PartViewRegistry parts, IEventBus bus,
        INotificationService notifications, ElectricalWirePresentation presentation,
        NearFarInteractor left, NearFarInteractor right)
    {
        enabled = false;
        _assembly = assembly;
        _parts = parts;
        _bus = bus;
        _notifications = notifications;
        _presentation = presentation;
        _left = left;
        _right = right;
        _toggle = bus.Subscribe<ToggleElectricalWireToolRequest>(_ => Toggle());
        _preflight = bus.Subscribe<ValidateDroneRequest>(_ => Cancel());
    }

    private void Toggle()
    {
        if (!gameObject.activeInHierarchy) return;
        if (enabled)
        {
            Cancel();
            return;
        }

        _hand = _right != null && _right.isActiveAndEnabled ? _right : _left;
        if (_hand == null || !_hand.isActiveAndEnabled)
        {
            _notifications.Warning("Для подключения провода нужен активный контроллер.");
            return;
        }

        _activationFrame = Time.frameCount;
        _nextScan = 0;
        enabled = true;
        var handName = _hand == _right ? "правым" : "левым";
        _notifications.Info($"Поднесите штекер к детали и нажмите триггер {handName} контроллером.");
        PublishState(true);
    }

    private void LateUpdate()
    {
        if (_hand != null && _hand.selectInput.ReadWasPerformedThisFrame())
        {
            Cancel();
            return;
        }
        if (_hand == null || !_hand.isActiveAndEnabled ||
            (!ReferenceEquals(_source, null) && (_source == null || !_assembly.CanWirePart(_source.InstanceId))))
        {
            Cancel();
            return;
        }

        if (Time.unscaledTime >= _nextScan)
        {
            _nextScan = Time.unscaledTime + ScanInterval;
            FindTarget(ElectricalWirePresentation.GetRayTip(_hand.transform));
        }
        _presentation.ShowPreview(_hand.transform, _source, _sourcePort, _target, _targetPort);
    }

    private void FindTarget(Vector3 tip)
    {
        if (IsMenuInFront(tip))
        {
            _target = null;
            _targetPort = null;
            return;
        }

        float best = Reach;
        DronePartView selected = null;
        string selectedPort = null;
        if (_target != null && IsCandidate(_target))
        {
            float distance = DistanceToTarget(_target, tip, out var port);
            if (distance <= Reach + TargetRetention)
            {
                selected = _target;
                selectedPort = port;
                best = distance - TargetRetention;
            }
        }

        foreach (var part in _parts.AllPartViews)
        {
            if (part == null || part == selected || !IsCandidate(part)) continue;
            float distance = DistanceToTarget(part, tip, out var port);
            if (distance >= best) continue;
            selected = part;
            selectedPort = port;
            best = distance;
        }
        _target = selected;
        _targetPort = selectedPort;
    }

    private float DistanceToTarget(DronePartView part, Vector3 tip, out string port)
    {
        port = ElectricalConnectorPose.Select(part, tip).PortId;
        var position = _presentation.PreviewTargetPosition(_source, _sourcePort, part, port, tip);
        return Vector3.Distance(position, tip);
    }

    private bool IsMenuInFront(Vector3 tip) =>
        _hand.TryGetCurrentUIRaycastResult(out var hit) &&
        hit.distance <= Vector3.Distance(_hand.transform.position, tip);

    private bool IsCandidate(DronePartView part) => part != _source &&
        _assembly.CanWirePart(part.InstanceId) && (_source == null ||
            !_assembly.HasElectricalWire(_source.InstanceId, part.InstanceId));

    public bool TryHandleTrigger(NearFarInteractor interactor, ControllerHand hand)
    {
        if (!isActiveAndEnabled || interactor != _hand) return false;
        if (Time.frameCount == _activationFrame || _target == null || !IsCandidate(_target))
            return true;

        var tip = ElectricalWirePresentation.GetRayTip(_hand.transform);
        if (IsMenuInFront(tip)) return true;
        var position = _presentation.PreviewTargetPosition(_source, _sourcePort, _target, _targetPort, tip);
        if (Vector3.Distance(tip, position) > Reach + TargetRetention) return true;

        var target = _target;
        var targetPort = _targetPort;
        _target = null;
        _targetPort = null;
        _nextScan = 0;
        if (_source == null)
        {
            _source = target;
            _sourcePort = targetPort;
            _notifications.Info("Первый конец подключён. Поднесите второй к другой детали.");
        }
        else
        {
            _bus.Publish(new ElectricalWireRequest
            {
                FirstPartId = _source.InstanceId,
                SecondPartId = target.InstanceId,
                FirstPortId = _sourcePort,
                SecondPortId = targetPort
            });
            Cancel();
        }

        _bus.Publish(new HapticFeedbackRequestedEvent
        {
            Hand = hand,
            Amplitude = .2f,
            Duration = .045f,
            Timestamp = DateTime.UtcNow
        });
        return true;
    }

    private void Cancel()
    {
        if (!enabled) return;
        enabled = false;
        PublishState(false);
    }

    private void OnDisable()
    {
        _hand = null;
        _source = null;
        _target = null;
        _sourcePort = null;
        _targetPort = null;
        _presentation?.HidePreview();
    }

    private void PublishState(bool active) =>
        _bus?.Publish(new ElectricalWireToolChangedEvent { Active = active });

    private void OnDestroy()
    {
        _toggle?.Dispose();
        _preflight?.Dispose();
    }
}
