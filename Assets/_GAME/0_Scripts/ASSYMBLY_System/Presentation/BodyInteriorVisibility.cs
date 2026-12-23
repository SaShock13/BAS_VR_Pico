internal static class BodyInteriorVisibility
{
    internal static void Apply(DronePartView[] views, Clean_AssemblySystem assembly)
    {
        foreach (var view in views)
        {
            if (!TryGetInstalledPart(assembly, view, out var part) || part.Type != PartType.Body)
                continue;

            foreach (var candidate in views)
                if (TryGetInstalledPart(assembly, candidate, out var interior) && IsInteriorPart(interior.Type))
                    candidate.SetHiddenByBody(true);

            return;
        }
    }

    private static bool TryGetInstalledPart(Clean_AssemblySystem assembly, DronePartView view, out PartDomainState part) =>
        assembly.TryGetPartDomainState(view.InstanceId, out part) &&
        part.LifecycleState == PartLifecycleState.Installed;

    private static bool IsInteriorPart(PartType type) =>
        type is PartType.FlyController or PartType.Esc or PartType.RadioReceiver or PartType.VideoUnit
            or PartType.Battery;
}
