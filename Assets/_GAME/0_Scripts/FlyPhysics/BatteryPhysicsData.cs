public class BatteryPhysicsData
{
    public event System.Action Depleted;
    private bool _depletionReported;

    public void ReportDepletion()
    {
        if (_depletionReported) return;
        _depletionReported = true;
        Depleted?.Invoke();
    }

    public float CapacityMah;

    public float CurrentChargeMah;

    public float NominalBatteryVoltage;

    public float FullVoltage;

    public float EmptyVoltage;

    public float InternalResistance;

    public float ActualVoltage;

    public float CurrentDraw;
}
