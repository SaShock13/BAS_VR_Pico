public sealed class DroneReadinessService
{
    private readonly StructuralValidator _structural;
    private readonly ElectricalWiringValidator _electrical;
    private readonly VideoSystemValidator _videoSystem;

    private readonly DroneValidationService _flight;

    private readonly DronePhysicsStatsBuilder _statsBuilder;

    public DroneReadinessService(
        StructuralValidator structural,
        VideoSystemValidator videoSystem,
        DronePhysicsStatsBuilder statsBuilder,
        DroneValidationService flight, ElectricalWiringValidator electrical)
    {
        _structural = structural;
        _videoSystem = videoSystem;
        _statsBuilder = statsBuilder;
        _flight = flight;
        _electrical = electrical;
    }

    public DroneReadinessResult ValidateAssembly(DroneValidationContext context)
    {
        var structuralResult = _structural.Validate(context);
        var result = new DroneReadinessResult
        {
            IsReady = structuralResult.IsPassed,
            TotalScore = structuralResult.Score,
            Groups = { structuralResult, _videoSystem.Validate(context) }
        };
        if (!AddElectricalCheck(context, result))
        {
            result.IsReady = false;
            result.TotalScore = 0;
        }
        return result;
    }

    public DroneReadinessResult Validate(
        DroneValidationContext context)
    {
        var result = new DroneReadinessResult();

        ValidationGroupResult structuralResult =
            _structural.Validate(context);

        result.Groups.Add(structuralResult);
        result.Groups.Add(_videoSystem.Validate(context));

        bool electricalPassed = AddElectricalCheck(context, result);
        if (!structuralResult.IsPassed)
        {
            result.IsReady = false;
            result.TotalScore = 0;

            return result;
        }              

        context.physicsData = _statsBuilder.Build(context.Parts, context.droneTransform);

        DroneValidationResult flightResult =
            _flight.Validate(context);

        result.Groups.AddRange(
            flightResult.Groups);

        result.TotalScore = electricalPassed ? flightResult.TotalScore : 0;

        result.IsReady = electricalPassed && flightResult.IsReady;

        return result;
    }

    private bool AddElectricalCheck(DroneValidationContext context, DroneReadinessResult result)
    {
        if (!context.FullValidation || !DroneValidationSettings.WiringValidation) return true;
        var electrical = _electrical.Validate(context);
        result.Groups.Add(electrical);
        return electrical.IsPassed;
    }
}
