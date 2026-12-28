using System;
using System.Collections.Generic;
using System.Linq;
using Zenject;

public sealed class ValidateDroneRequest : IAppEvent
{
    public string EventId => nameof(ValidateDroneRequest);
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string DroneId;
    public TMPro.TMP_FontAsset PresentationFont;
}

/// <summary>Validation belongs to the current assembly session and is never restored from saves.</summary>
public sealed class DroneValidationStateService : IInitializable, IDisposable
{
    private readonly IEventBus _bus;
    private readonly Clean_AssemblySystem _assembly;
    private readonly IPartConfigRepository _configs;
    private readonly DroneReadinessService _readiness;
    private readonly GeometryCollisionHighlightService _geometryHighlights;
    private readonly INotificationService _notifications;
    private readonly Dictionary<string, DroneReadinessResult> _results = new();
    private readonly List<IDisposable> _subscriptions = new();
    public event Action Changed;
    private DronePreflightPresentation _presentation;

    public DroneValidationStateService(IEventBus bus, Clean_AssemblySystem assembly,
        IPartConfigRepository configs, DroneReadinessService readiness, INotificationService notifications, [InjectOptional] GeometryCollisionHighlightService geometryHighlights = null)
    {
        _bus = bus;
        _assembly = assembly;
        _configs = configs;
        _readiness = readiness;
        _geometryHighlights = geometryHighlights;
        _notifications = notifications;
    }

    public void Initialize()
    {
        DroneValidationSettings.Changed += Invalidate;
        _subscriptions.Add(_bus.Subscribe<ValidateDroneRequest>(OnValidateRequested));
        _subscriptions.Add(_bus.Subscribe<PartGrabStartedEvent>(_ =>
        {
            if (_presentation != null) _presentation.ReturnDrone();
        }));
        _subscriptions.Add(_bus.Subscribe<DronesRebuiltEvent>(_ => Invalidate()));
        _subscriptions.Add(_bus.Subscribe<ElectricalWiringChangedEvent>(_ =>
        {
            if (DroneValidationSettings.CheckElectricalConnections) Invalidate();
        }));
        _subscriptions.Add(_bus.Subscribe<AssemblyGeometryChangedEvent>(_ => Invalidate()));
        _subscriptions.Add(_bus.Subscribe<PartVisualChangedEvent>(_ => Invalidate()));
    }

    private void OnValidateRequested(ValidateDroneRequest request)
    {
        if (_presentation != null) return;
        var result = Validate(request.DroneId);
        if (result == null)
        {
            _notifications.Warning("Не удалось проверить дрон. Выберите загруженный дрон и повторите валидацию.");
            return;
        }
        var droneId = request.DroneId;
        _presentation = DronePreflightPresentation.Open(_assembly, droneId, result,
            request.PresentationFont, () =>
            {
                if (result.IsReady && GetResult(droneId) == result)
                    _bus.Publish(new ManualDroneValidationPassedEvent(droneId));
                else if (!result.IsReady && GetResult(droneId) == result)
                    _bus.Publish(new ManualDroneValidationFailedEvent(droneId));
            }, () => _geometryHighlights?.Clear(droneId), step =>
            {
                if (step.GeometryCollisions.Count > 0)
                    _geometryHighlights?.Show(droneId, result);
            });
        if (_presentation == null)
        {
            _geometryHighlights?.Clear(droneId);
            ShowValidationResult(result);
            if (!result.IsReady && GetResult(droneId) == result)
                _bus.Publish(new ManualDroneValidationFailedEvent(droneId));
        }
    }

    public bool MeetsMissionRequirements(string droneId, DroneRequirements requirements)
    {
        DroneReadinessResult result;
        try
        {
            result = Check(droneId, requirements ?? new DroneRequirements { CheckCollisions = false }, true);
        }
        catch (Exception exception)
        {
            UnityEngine.Debug.LogException(exception);
            result = null;
        }
        if (result == null)
        {
            _notifications.Error("Миссия не запущена: не удалось проверить выбранный дрон.");
            return false;
        }
        if (!result.IsReady) PublishValidationToast(result, "Миссия не запущена");
        return result.IsReady;
    }

    public bool ValidateForFlight(string droneId)
    {
        var result = Validate(droneId);
        if (result == null)
            _notifications.Warning("Валидация сборки не пройдена. Не удалось проверить выбранный дрон.");
        else if (!result.IsReady)
            PublishValidationToast(result, "Валидация сборки не пройдена");
        return result?.IsReady == true;
    }

    private void ShowValidationResult(DroneReadinessResult result) =>
        PublishValidationToast(result, result.StatusText);

    private void PublishValidationToast(DroneReadinessResult result, string heading)
    {
        var details = result.GetDetailsText();
        if (details.Length == 0)
        {
            if (result.IsReady) _notifications.Info(result.StatusText);
            else _notifications.Warning(heading);
            return;
        }

        // Keep every reason readable in the fixed-size VR toast instead of truncating it.
        const int pageLength = 140;
        while (details.Length > 0)
        {
            int length = Math.Min(pageLength, details.Length);
            if (length < details.Length)
            {
                int boundary = details.LastIndexOf(' ', length - 1, length);
                if (boundary > 0) length = boundary;
            }
            int lineBreaks = 0;
            for (int i = 0; i < length; i++)
                if (details[i] == '\n' && ++lineBreaks == 3)
                {
                    length = i;
                    break;
                }
            var text = heading + "\n" + details.Substring(0, length);
            if (result.IsReady) _notifications.Info(text, 6f);
            else _notifications.Warning(text, 6f);
            details = details.Substring(length).TrimStart();
        }
    }

    public DroneReadinessResult GetResult(string droneId) =>
        droneId != null && _results.TryGetValue(droneId, out var result) ? result : null;

    public bool IsValidated(string droneId) => GetResult(droneId)?.IsReady == true;

    public DroneReadinessResult Validate(string droneId)
    {
        if (string.IsNullOrEmpty(droneId)) return null;
        // Revoke the previous manual result before running checks.
        if (_results.Remove(droneId)) Changed?.Invoke();
        var result = Check(droneId, null, false);
        if (result == null) return null;
        _results[droneId] = result;
        Changed?.Invoke();
        return result;
    }

    private DroneReadinessResult Check(string droneId, DroneRequirements requirements, bool enforceMissionLimits)
    {
        if (!_assembly.TryGetDroneForPart(droneId, out var drone) || drone.InstanceId != droneId)
            return null;
        var root = _assembly.GetViewById(droneId);
        if (root == null) return null;
        var parts = new List<PartDomainState>(drone.partInstanseIds.Count);
        foreach (var partId in drone.partInstanseIds)
        {
            if (!_assembly.TryGetPartDomainState(partId, out var part) ||
                !part.isLoaded || _assembly.GetViewById(partId) == null)
                return null;
            parts.Add(part);
        }
        var context = new DroneValidationContext
        {
            Drone = drone,
            Parts = parts,
            PartsByType = parts.GroupBy(p => _configs.Get(p.PartId).PartType)
                .ToDictionary(g => g.Key, g => g.ToList()),
            droneTransform = root.transform,
            Requirements = requirements,
            EnforceMissionLimits = enforceMissionLimits,
            FullValidation = DroneValidationSettings.FullValidation
        };
        return enforceMissionLimits ? _readiness.Validate(context) : _readiness.ValidateAssembly(context);
    }

    public void Invalidate()
    {
        if (_presentation != null) _presentation.CloseImmediately();
        if (_results.Count == 0) return;
        _results.Clear();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        DroneValidationSettings.Changed -= Invalidate;
        if (_presentation != null) _presentation.CloseImmediately();
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
        _results.Clear();
    }
}
