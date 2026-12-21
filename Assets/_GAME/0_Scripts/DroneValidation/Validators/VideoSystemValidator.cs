using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class VideoSystemValidator
{
    private readonly Clean_AssemblySystem _assembly;
    private readonly IPartConfigRepository _configs;

    public VideoSystemValidator(Clean_AssemblySystem assembly, IPartConfigRepository configs)
    {
        _assembly = assembly;
        _configs = configs;
    }

    public ValidationGroupResult Validate(DroneValidationContext context)
    {
        var result = new ValidationGroupResult { GroupName = "Видеосистема", Score = 100 };
        var installed = context.Parts.Where(p => p.LifecycleState == PartLifecycleState.Installed ||
            p.InstanceId == context.Drone.InstanceId).ToArray();
        var antennas = installed.Where(p => p.Type == PartType.VideoAntenna).ToArray();
        bool hasCamera = installed.Any(p => p.Type == PartType.Camera);
        bool hasTransmitter = installed.Any(p => p.Type == PartType.VideoUnit);
        if (!hasCamera && !hasTransmitter && antennas.Length == 0) return result;

        var missing = new List<string>(3);
        if (!hasCamera) missing.Add("камера");
        if (!hasTransmitter) missing.Add("видеопередатчик");
        if (antennas.Length == 0) missing.Add("видеоантенна");
        if (missing.Count > 0) Warn(result, "Не хватает деталей видеосистемы: " + string.Join(", ", missing) + ".");

        foreach (var antenna in antennas)
        {
            var view = _assembly.GetViewById(antenna.InstanceId);
            var tip = view != null ? view.GetComponent<VideoAntennaTip>()?.Volume : null;
            if (tip == null)
            {
                Warn(result, "Не удалось проверить положение кончика видеоантенны.");
                continue;
            }

            var obstacles = new HashSet<string>();
            foreach (var part in installed)
            {
                if (part.InstanceId == antenna.InstanceId) continue;
                var other = _assembly.GetViewById(part.InstanceId);
                if (other == null || !Intersects(tip, other, part.Type == PartType.Body)) continue;
                var config = _configs.Get(part.PartId);
                obstacles.Add(string.IsNullOrEmpty(config.DisplayName) ? part.PartId : config.DisplayName);
            }
            if (obstacles.Count > 0)
                Warn(result, "Кончик видеоантенны внутри или пересекает: " + string.Join(", ", obstacles) + ".");
        }
        return result;
    }

    private static bool Intersects(BoxCollider tip, DronePartView other, bool isBody)
    {
        var tipBounds = new Bounds(tip.center, tip.size);
        var localTipBounds = MountingBounds.Transform(tipBounds,
            other.transform.worldToLocalMatrix * tip.transform.localToWorldMatrix);
        bool insideEnvelope = other.HasMountingBounds &&
            MountingBounds.Overlaps(other.LocalMountingBounds, localTipBounds);
        if (other.HasMountingBounds && !insideEnvelope) return false;

        // The entire head must clear the body envelope, including its hollow interior.
        if (isBody && insideEnvelope) return true;

        var envelope = other.GrabEnvelope != null ? other.GrabEnvelope.MainCollider : null;
        var tipTransform = tip.transform;
        bool hasSolidCollider = false;
        foreach (var collider in other.GetComponentsInChildren<Collider>())
        {
            if (!collider.enabled || collider.isTrigger || collider == envelope ||
                collider.GetComponentInParent<DronePartView>() != other) continue;

            hasSolidCollider = true;
            var pose = collider.transform;
            if (Physics.ComputePenetration(tip, tipTransform.position, tipTransform.rotation,
                collider, pose.position, pose.rotation, out _, out _)) return true;
        }

        return !hasSolidCollider && insideEnvelope;
    }

    private static void Warn(ValidationGroupResult result, string message) =>
        result.Messages.Add(new ValidationMessage(ValidationSeverity.Warning, message));
}
