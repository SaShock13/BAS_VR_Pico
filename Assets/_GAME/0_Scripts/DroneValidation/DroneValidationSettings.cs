using System;
using UnityEngine;

public static class DroneValidationSettings
{
    private const string FullValidationKey = "Assembly.FullDroneValidation";

    public static bool FullValidation => PlayerPrefs.GetInt(FullValidationKey, 0) != 0;
    public static event Action Changed;

    public static void SetFullValidation(bool full)
    {
        if (FullValidation == full) return;
        PlayerPrefs.SetInt(FullValidationKey, full ? 1 : 0);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }
}
