using System.Collections.Generic;
using System.Linq;

public sealed class StructuralValidator
{

    private readonly IDroneAnalyzer _analyzer;
    private readonly IPartConfigRepository _configs;

    public StructuralValidator(IDroneAnalyzer analyzer, IPartConfigRepository configs)
    {
        _analyzer = analyzer;
        _configs = configs;
    }

    public ValidationGroupResult Validate(
        DroneValidationContext context)
    {

        ValidationGroupResult result =
            new()
            {
                GroupName =
                    "Конструктивная целостность",
                Score = 100
            };




        AddCheck(result, "Батарея", step => ValidateBattery(context, step));
        AddCheck(result, "Моторы", step => ValidateMotors(context, step));
        AddCheck(result, "Пропеллеры", step => ValidatePropellers(context, step));
        if (context.FullValidation)
        {
            AddCheck(result, "Контроллер", step => ValidateFlightController(context, step));
            AddCheck(result, "ESC", step => ValidateEsc(context, step));
            AddCheck(result, "Приёмник и антенна", step => ValidateRadio(context, step));
        }

        if (!result.IsPassed)
            result.Score = 0;
        else
            result.Messages.Add(
                new ValidationMessage(
                    ValidationSeverity.Info,
                    $"Дрон имеет все детали , необходимые для полета"));

        return result;
    }


    private static void AddCheck(ValidationGroupResult group, string title,
        System.Action<ValidationGroupResult> check)
    {
        var step = new ValidationGroupResult { GroupName = title };
        check(step);
        group.Steps.Add(step);
        group.Messages.AddRange(step.Messages);
    }

    private void ValidateBattery(
    DroneValidationContext context,
    ValidationGroupResult result)
    {
        if (!_analyzer.HasPart(context, PartType.Battery))
        {
            result.Messages.Add(
                new ValidationMessage(
                    ValidationSeverity.Error,
                    "Отсутствует аккумулятор"));
        }
    }

    private void ValidateFlightController(
    DroneValidationContext context,
    ValidationGroupResult result)
    {
        if (!HasInstalledPart(context, PartType.FlyController))
        {
            result.Messages.Add(
                new ValidationMessage(
                    ValidationSeverity.Error,
                    "Отсутствует контроллер управления"));
        }
    }

    private bool HasInstalledPart(DroneValidationContext context, PartType type) =>
        _analyzer.GetParts(context, type).Any(part => part.LifecycleState == PartLifecycleState.Installed);

    private void ValidateRadio(DroneValidationContext context, ValidationGroupResult result)
    {
        var receivers = InstalledRadioProtocols(context, PartType.RadioReceiver);
        var antennas = InstalledRadioProtocols(context, PartType.RadioAntenna);
        bool hasReceiver = receivers.Count != 0;
        bool hasAntenna = antennas.Count != 0;
        if (hasReceiver && hasAntenna)
        {
            if (!receivers.SetEquals(antennas))
            {
                result.Messages.Add(new ValidationMessage(ValidationSeverity.Error,
                    $"Несовместимый радиопротокол. Приёмники: {string.Join(", ", receivers.OrderBy(p => p))}. " +
                    $"Антенны: {string.Join(", ", antennas.OrderBy(p => p))}. " +
                    "Установите антенну того же протокола, что и приёмник."));
            }
            return;
        }

        if (HasInstalledPart(context, PartType.RadioReceiverWithAntenna)) return;

        var reason = !hasReceiver && !hasAntenna
            ? "Отсутствуют радиоприёмник и его антенна."
            : !hasReceiver ? "Отсутствует радиоприёмник." : "Отсутствует антенна радиоприёмника.";
        result.Messages.Add(new ValidationMessage(ValidationSeverity.Error, reason));
    }

    private HashSet<RadioProtocol> InstalledRadioProtocols(DroneValidationContext context, PartType type) =>
        new(_analyzer.GetParts(context, type)
            .Where(part => part.LifecycleState == PartLifecycleState.Installed)
            .Select(part => _configs.Get(part.PartId).RadioLinkProtocol));

    private void ValidateEsc(DroneValidationContext context, ValidationGroupResult result)
    {
        var motors = _analyzer.GetParts(context, PartType.Motor);
        var regulators = _analyzer.GetParts(context, PartType.Esc);
        if (motors.Count == 4 && regulators.Count == 1 &&
            regulators[0].LifecycleState == PartLifecycleState.Installed &&
            _configs.Get(regulators[0].PartId).EscMotorChannels == 4) return;

        var coveredSockets = new HashSet<(string ownerId, string socketId)>();
        foreach (var esc in regulators)
        {
            if (esc.LifecycleState != PartLifecycleState.Installed ||
                _configs.Get(esc.PartId).EscMotorChannels != 1) continue;

            var socketId = _analyzer.GetEscMotorSocketId(esc);
            if (!string.IsNullOrEmpty(socketId))
                coveredSockets.Add((esc.AttachedPartInstanceId, socketId));
        }

        int covered = motors.Count(motor => coveredSockets.Contains((motor.AttachedPartInstanceId, motor.AttachedSocketId)));
        if (motors.Count > 0 && regulators.Count == motors.Count && covered == motors.Count) return;

        string reason = motors.Count == 4
            ? "Установите один ESC 4 в 1 или по одному одиночному ESC на каждый луч с мотором."
            : "Установите по одному одиночному ESC на каждый луч с мотором.";
        if (motors.Count > 0) reason += $" Моторов с одиночным ESC: {covered} из {motors.Count}.";
        result.Messages.Add(new ValidationMessage(ValidationSeverity.Error, reason));
    }

    private void ValidateMotors(
    DroneValidationContext context,
    ValidationGroupResult result)
    {
        if (_analyzer.CountParts(context, PartType.Motor) == 0)
        {
            result.Messages.Add(
                new ValidationMessage(
                    ValidationSeverity.Error,
                    "Отсутствуют двигатели"));
        }
    }

    private void ValidatePropellers(
    DroneValidationContext context,
    ValidationGroupResult result)
    {
        foreach (PartDomainState motor
                 in _analyzer.GetParts(context, PartType.Motor))
        {
            bool hasPropeller =
                _analyzer.GetParts(context, PartType.Propeller).Any(
                    p =>
                    p.AttachedPartInstanceId ==
                    motor.InstanceId);

            if (!hasPropeller)
            {
                result.Messages.Add(
                    new ValidationMessage(
                        ValidationSeverity.Error,
                        $"На моторе «{PartInfoText.Title(_configs.Get(motor.PartId))}» отсутствует пропеллер"));
            }
        }

        //foreach (PropellerPart propeller
        //         in drone.Propellers)
        //{
        //    bool motorExists =
        //        drone.Motors.Any(
        //            x =>
        //            x.PartId ==
        //            propeller.AttachedMotorId);

        //    if (!motorExists)
        //    {
        //        result.Messages.Add(
        //            new ValidationMessage(
        //                ValidationSeverity.Warning,
        //                $"Пропеллер {propeller.Name} не установлен на двигатель"));
        //    }
        //}
    }

}
