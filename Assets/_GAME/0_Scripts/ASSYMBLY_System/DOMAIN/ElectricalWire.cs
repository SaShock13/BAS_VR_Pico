using System;

[Serializable]
public struct ElectricalEndpoint
{
    public const string UniversalPort = "universal";
    public string PartId;
    public string PortId;

    public ElectricalEndpoint(string partId, string portId = null)
    {
        PartId = partId;
        PortId = string.IsNullOrEmpty(portId) ? UniversalPort : portId;
    }
}

[Serializable]
public struct ElectricalWire
{
    public const string UniversalType = "universal";
    public ElectricalEndpoint A;
    public ElectricalEndpoint B;
    public string WireType;

    public ElectricalWire(string first, string second, string firstPort = null, string secondPort = null)
    {
        A = new ElectricalEndpoint(first, firstPort);
        B = new ElectricalEndpoint(second, secondPort);
        WireType = UniversalType;
    }

    public bool Connects(string first, string second) =>
        (A.PartId == first && B.PartId == second) || (A.PartId == second && B.PartId == first);

    public string OtherPart(string partId) =>
        A.PartId == partId ? B.PartId : B.PartId == partId ? A.PartId : null;

    public static bool Supports(PartType type) => type is PartType.FlyController or PartType.Esc
        or PartType.Motor or PartType.Battery or PartType.RadioReceiver or PartType.RadioReceiverWithAntenna
        or PartType.RadioAntenna or PartType.Antenna or PartType.VideoUnit or PartType.VideoAntenna or PartType.Camera
        or PartType.GpsModule;
}
