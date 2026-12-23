using UnityEngine;
using System;
using System.Collections.Generic;

public enum TutorialKind { Assembly, Customization, Flight }

[CreateAssetMenu(menuName = "Mission System/Tutorial Catalog")]
public sealed class TutorialCatalog : ScriptableObject
{
    public MissionDefinition Assembly;
    public MissionDefinition Customization;
    public MissionDefinition Flight;
    public FlightEnvironmentCatalog FlightEnvironments;
    public AssemblySaveData DemoDrone = new();
    public MissionDefinition Get(TutorialKind kind) => kind == TutorialKind.Assembly ? Assembly :
        kind == TutorialKind.Customization ? Customization : Flight;

    public AssemblySaveData CreateDemoDrone()
    {
        var copy = JsonUtility.FromJson<AssemblySaveData>(JsonUtility.ToJson(DemoDrone));
        var ids = new Dictionary<string, string>();
        foreach (var part in copy.Parts) ids.Add(part.InstanceId, Guid.NewGuid().ToString("N"));
        foreach (var part in copy.Parts)
        {
            part.InstanceId = ids[part.InstanceId];
            if (!string.IsNullOrEmpty(part.AttachedPartId)) part.AttachedPartId = ids[part.AttachedPartId];
        }
        for (int i = 0; i < copy.Wires.Count; i++)
        {
            var wire = copy.Wires[i];
            wire.A.PartId = ids[wire.A.PartId]; wire.B.PartId = ids[wire.B.PartId];
            copy.Wires[i] = wire;
        }
        return copy;
    }
}
