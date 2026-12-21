public static class DroneAssemblyRules
{
    public const PartType RootPartType = PartType.BottomPlate;
    public const string BodySocketId = "mount/Body/root";

    public static bool AllowsZoneOverlap(PartType first, PartType second) =>
        (first == PartType.RadioAntenna && second == PartType.Body) ||
        (second == PartType.RadioAntenna && first == PartType.Body);

    public static bool IsRoot(PartDomainState part) =>
        part != null && part.Type == RootPartType && string.IsNullOrEmpty(part.AttachedPartInstanceId);
}
