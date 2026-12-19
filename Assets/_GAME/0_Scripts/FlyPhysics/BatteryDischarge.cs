using UnityEngine;

public static class BatteryDischarge
{
    public static float MotorCurrent(MotorPhysicsData motor, float throttle) =>
        Mathf.Lerp(motor.IdleCurrent, motor.MaxCurrent, throttle);

    public static void Step(BatteryPhysicsData battery, float current, float deltaTime)
    {
        if (battery == null) return;
        battery.CurrentDraw = current;
        battery.CurrentChargeMah = Mathf.Max(0f, battery.CurrentChargeMah - current * deltaTime / 3600f * 1000f);
        float charge = battery.CapacityMah > 0f ? battery.CurrentChargeMah / battery.CapacityMah : 0f;
        float voltage = Mathf.Lerp(battery.EmptyVoltage, battery.FullVoltage, charge);
        battery.ActualVoltage = Mathf.Max(0f, voltage - current * battery.InternalResistance);
    }
}
