public sealed class DroneReadinessService
{
    private readonly StructuralValidator _structural;
    private readonly PropellerGeometryValidator _geometry;
    private readonly ElectricalWiringValidator _electrical;
    private readonly VideoSystemValidator _videoSystem;

    private readonly DroneValidationService _flight;

    private readonly DronePhysicsStatsBuilder _statsBuilder;

    public DroneReadinessService(
        StructuralValidator structural,
        VideoSystemValidator videoSystem,
        DronePhysicsStatsBuilder statsBuilder,
        DroneValidationService flight, ElectricalWiringValidator electrical, PropellerGeometryValidator geometry)
    {
        _structural = structural;
        _geometry = geometry;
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
            Groups = { structuralResult }
        };
        AddVideoSystemCheck(context, result);
        bool geometryPassed = AddGeometryCheck(context, result);
        if (!AddElectricalCheck(context, result) || !geometryPassed)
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
        AddVideoSystemCheck(context, result);

        bool geometryPassed = AddGeometryCheck(context, result);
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

        result.TotalScore = electricalPassed && geometryPassed ? flightResult.TotalScore : 0;

        result.IsReady = electricalPassed && geometryPassed && flightResult.IsReady;

        return result;
    }

    private void AddVideoSystemCheck(DroneValidationContext context, DroneReadinessResult result)
    {
        foreach (var part in context.Parts)
        {
            if (part.LifecycleState != PartLifecycleState.Installed &&
                part.InstanceId != context.Drone.InstanceId) continue;
            if (part.Type != PartType.Camera && part.Type != PartType.VideoUnit &&
                part.Type != PartType.VideoAntenna) continue;

            result.Groups.Add(_videoSystem.Validate(context));
            return;
        }
    }

    private bool AddGeometryCheck(DroneValidationContext context, DroneReadinessResult result)
    {
        if (!DroneValidationSettings.GeometryValidation) return true;
        var geometry = _geometry.Validate(context);
        result.Groups.Add(geometry);
        return geometry.IsPassed;
    }

    private bool AddElectricalCheck(DroneValidationContext context, DroneReadinessResult result)
    {
        if (!context.FullValidation || !DroneValidationSettings.WiringValidation) return true;
        var electrical = _electrical.Validate(context);
        result.Groups.Add(electrical);
        return electrical.IsPassed;
    }
}
