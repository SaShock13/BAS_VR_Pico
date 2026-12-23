using System.Collections.Generic;
using System.Linq;

public sealed class ElectricalWiringValidator
{
    private readonly Clean_AssemblySystem _assembly;
    private readonly IPartConfigRepository _configs;
    private readonly IDroneAnalyzer _analyzer;

    public ElectricalWiringValidator(Clean_AssemblySystem assembly, IPartConfigRepository configs,
        IDroneAnalyzer analyzer)
    {
        _assembly = assembly;
        _configs = configs;
        _analyzer = analyzer;
    }

    public ValidationGroupResult Validate(DroneValidationContext context)
    {
        var result = new ValidationGroupResult { GroupName = "Электрические соединения", Score = 100 };
        var parts = context.Parts.Where(p => p.LifecycleState == PartLifecycleState.Installed)
            .ToLookup(p => p.Type);
        var controllers = parts[PartType.FlyController].ToArray();
        var regulators = parts[PartType.Esc].ToArray();
        var receivers = parts[PartType.RadioReceiver].ToArray();
        var radioAntennas = parts[PartType.RadioAntenna].Concat(parts[PartType.Antenna]).ToArray();
        var videoUnits = parts[PartType.VideoUnit].ToArray();

        RequireConnections(result, parts[PartType.Battery], controllers, "полётный контроллер");
        RequireConnections(result, regulators, controllers, "полётный контроллер");
        RequireConnections(result, receivers.Concat(parts[PartType.RadioReceiverWithAntenna]),
            controllers, "полётный контроллер");
        RequireConnections(result, videoUnits, controllers, "полётный контроллер");
        RequireConnections(result, parts[PartType.GpsModule], controllers, "полётный контроллер");
        RequireConnections(result, parts[PartType.Camera], videoUnits, "видеомодуль");
        RequireConnections(result, parts[PartType.VideoAntenna], videoUnits, "видеомодуль");

        foreach (var receiver in receivers)
        {
            var protocol = _configs.Get(receiver.PartId).RadioLinkProtocol;
            RequireConnections(result, new[] { receiver }, radioAntennas
                .Where(antenna => _configs.Get(antenna.PartId).RadioLinkProtocol == protocol), "радиоантенна");
        }
        foreach (var antenna in radioAntennas)
        {
            var protocol = _configs.Get(antenna.PartId).RadioLinkProtocol;
            RequireConnections(result, new[] { antenna }, receivers
                .Where(receiver => _configs.Get(receiver.PartId).RadioLinkProtocol == protocol), "радиоприёмник");
        }

        foreach (var motor in parts[PartType.Motor])
        {
            var matching = regulators.Where(esc => _configs.Get(esc.PartId).EscMotorChannels == 4 ||
                (esc.AttachedPartInstanceId == motor.AttachedPartInstanceId &&
                _analyzer.GetEscMotorSocketId(esc) == motor.AttachedSocketId));
            RequireConnections(result, new[] { motor }, matching, "ESC этого мотора");
        }

        if (!result.IsPassed) result.Score = 0;
        return result;
    }

    private void RequireConnections(ValidationGroupResult result, IEnumerable<PartDomainState> sources,
        IEnumerable<PartDomainState> destinations, string destinationName)
    {
        foreach (var source in sources)
        {
            if (destinations.Any(target => _assembly.HasElectricalWire(source.InstanceId, target.InstanceId)))
                continue;
            var name = PartInfoText.Title(_configs.Get(source.PartId));
            var slot = source.Type is PartType.Motor or PartType.Esc && !string.IsNullOrEmpty(source.AttachedSocketId)
                ? $" ({source.AttachedSocketId})" : "";
            result.Messages.Add(new ValidationMessage(ValidationSeverity.Error,
                $"Нет соединения «{name}{slot} ↔ {destinationName}»."));
        }
    }
}
