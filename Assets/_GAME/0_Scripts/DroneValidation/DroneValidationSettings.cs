using System;
using UnityEngine;

public static class DroneValidationSettings
{
    private const string FullValidationKey = "Assembly.FullDroneValidation";
    private const string WiringValidationKey = "Assembly.WiringValidation";

    private const string GeometryValidationKey = "Assembly.GeometryValidation";
    public static bool GeometryValidation => PlayerPrefs.GetInt(GeometryValidationKey, 0) != 0;

    public static bool FullValidation => PlayerPrefs.GetInt(FullValidationKey, 0) != 0;
    public static bool WiringValidation => PlayerPrefs.GetInt(WiringValidationKey, 1) != 0;
    public static bool CheckElectricalConnections => FullValidation && WiringValidation;
    public static event Action Changed;

    public static void SetFullValidation(bool full)
    {
        if (FullValidation == full) return;
        PlayerPrefs.SetInt(FullValidationKey, full ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void SetGeometryValidation(bool enabled)
    {
        if (GeometryValidation == enabled) return;
        PlayerPrefs.SetInt(GeometryValidationKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void SetWiringValidation(bool enabled)
    {
        if (WiringValidation == enabled) return;
        PlayerPrefs.SetInt(WiringValidationKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }
}
