using UnityEngine;

public static class BatteryDischarge
{
    public const float DischargeTimeMultiplier = 4f;
    public static float MotorCurrent(MotorPhysicsData motor, float throttle) =>
        Mathf.Lerp(motor.IdleCurrent, motor.MaxCurrent, throttle);

    public static void Step(BatteryPhysicsData battery, float current, float deltaTime)
    {
        if (battery == null) return;
        battery.CurrentDraw = current;
        float chargeUsed = current * deltaTime / 3600f * 1000f / DischargeTimeMultiplier;
        if (FlightSession.AcceleratedBatteryDischarge) chargeUsed *= 10f;
        battery.CurrentChargeMah = Mathf.Max(0f, battery.CurrentChargeMah - chargeUsed);
        float charge = battery.CapacityMah > 0f ? battery.CurrentChargeMah / battery.CapacityMah : 0f;
        float voltage = Mathf.Lerp(battery.EmptyVoltage, battery.FullVoltage, charge);
        battery.ActualVoltage = Mathf.Max(0f, voltage - current * battery.InternalResistance);
        if (battery.CapacityMah > 0f && battery.CurrentChargeMah <= 0f)
            battery.ReportDepletion();
    }
}
