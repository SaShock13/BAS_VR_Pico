/// <summary>
/// Временный обьект для передачи дрона между сценами
/// </summary>
public static class FlightSession  
{
    internal static bool DroneFirstPersonEnabled { get; set; } = true;
    internal static bool AcceleratedBatteryDischarge { get; set; }
    public static string EnvironmentId;
    public static MissionDefinition Mission;
    internal static bool SkipTutorialAutoStart;
    internal static bool FreeFlightSelected;
    public static AssemblySaveData Drone;
    public static string DroneName;
    public static DronePhysicsData Physics;
    public static FlightMode Mode = FlightMode.Arcade;
    internal static event System.Action HudVisibilityChanged;
    private static int _hiddenHudFields;

    internal static bool IsHudFieldVisible(int index) => (_hiddenHudFields & (1 << index)) == 0;

    internal static void SetHudFieldVisible(int index, bool visible)
    {
        int bit = 1 << index;
        if (visible) _hiddenHudFields &= ~bit;
        else _hiddenHudFields |= bit;
        HudVisibilityChanged?.Invoke();
    }
}
