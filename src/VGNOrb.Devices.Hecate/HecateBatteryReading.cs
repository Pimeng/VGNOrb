namespace VGNOrb.Devices.Hecate;

/// <summary>
/// One battery reading from a HECATE device. The percentage is reported by the
/// device as-is (no voltage lookup or smoothing); voltage is only present on the
/// 17-byte protocol.
/// </summary>
public readonly record struct HecateBatteryReading(
    int Percentage,
    bool IsCharging,
    int? VoltageMillivolts);
