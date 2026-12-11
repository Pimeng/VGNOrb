namespace VGNOrb.Devices.Hecate;

/// <summary>
/// 17-byte HECATE report with report id 0x08, used by the <c>hid_usb</c> family
/// (G2M / G5M / G3M PRO / ULTRA and their receivers) through the vendor
/// <c>HIDUsb.dll</c> transport.
/// <para>
/// Layout: <c>[0]</c> report id 0x08, <c>[1]</c> command, <c>[2..5]</c> echoed
/// header, <c>[6]</c> battery percentage, <c>[7]</c> charging flag,
/// <c>[8..9]</c> big-endian voltage in mV, <c>[16]</c> checksum. All 17 bytes sum
/// to 0x55 modulo 256.
/// </para>
/// </summary>
public static class HecateHidUsbProtocol
{
    public const byte ReportId = 0x08;
    public const byte BatteryCommand = 0x04;
    public const int ReportLength = 17;
    public const byte ChecksumTarget = 0x55;

    /// <summary>
    /// Battery query: <c>08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49</c>.
    /// </summary>
    public static byte[] BuildBatteryRequest()
    {
        var frame = new byte[ReportLength];
        frame[0] = ReportId;
        frame[1] = BatteryCommand;
        frame[ReportLength - 1] = ComputeChecksum(frame.AsSpan(0, ReportLength - 1));
        return frame;
    }

    public static bool HasValidFrame(ReadOnlySpan<byte> report)
    {
        if (report.Length != ReportLength || report[0] != ReportId)
        {
            return false;
        }

        var sum = 0;
        foreach (var value in report)
        {
            sum += value;
        }

        return (sum & 0xFF) == ChecksumTarget;
    }

    /// <summary>
    /// Parses a battery reply. The percentage is reported as-is (the vendor DLL
    /// does not rescale it); a zero or unreadable voltage marks the frame invalid
    /// so that a failed read is never displayed as "0%".
    /// </summary>
    public static bool TryParseBattery(ReadOnlySpan<byte> report, out HecateBatteryReading reading)
    {
        reading = default;
        if (!HasValidFrame(report) || report[1] != BatteryCommand)
        {
            return false;
        }

        var percentage = report[6];
        var voltage = (report[8] << 8) | report[9];
        if (percentage > 100 || voltage <= 0)
        {
            return false;
        }

        reading = new HecateBatteryReading(percentage, report[7] != 0, voltage);
        return true;
    }

    public static byte ComputeChecksum(ReadOnlySpan<byte> bytesBeforeChecksum)
    {
        var sum = 0;
        foreach (var value in bytesBeforeChecksum)
        {
            sum += value;
        }

        return (byte)((ChecksumTarget - (sum & 0xFF)) & 0xFF);
    }
}
