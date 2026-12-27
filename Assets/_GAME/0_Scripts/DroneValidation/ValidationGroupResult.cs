using System.Collections.Generic;
using System.Linq;

public sealed class ValidationGroupResult
{
    public string GroupName;

    public float Score;

    public readonly List<(string FirstId, string SecondId)> GeometryCollisions = new();

    public readonly List<ValidationGroupResult> Steps = new();

    public readonly List<ValidationMessage> Messages =
        new();

    public bool IsPassed =>
        Messages.All(x => x.Severity != ValidationSeverity.Error);
}