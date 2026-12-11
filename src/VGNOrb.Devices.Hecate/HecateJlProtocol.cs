namespace VGNOrb.Devices.Hecate;

/// <summary>
/// 64-byte JL-style HECATE report (<c>D0 35 BB ...</c>) used by the G3 MAX, G5 MAX,
/// GX03 family and their wired / docked variants.
/// <para>
/// Layout (all lengths include the report id byte):
/// <c>[0]</c> report id 0xD0 (some devices answer 0xE0), <c>[1..2]</c> magic
/// <c>35 BB</c>, <c>[3]</c> payload length, <c>[4..]</c> payload. For the status
/// command the payload is <c>[4]=0x00</c> echo, <c>[5]</c> validity flag,
/// <c>[6]</c> battery percentage, <c>[7]</c> charging flag, followed by device
/// flags.
/// </para>
/// <para>
/// The request is five meaningful bytes padded with zeros to the report length
/// reported by Windows (<c>OutputReportByteLength</c>): <c>D0 35 BB 01 00</c>.
/// </para>
/// </summary>
public static class HecateJlProtocol
{
    public const byte ReportIdD0 = 0xD0;
    public const byte ReportIdE0 = 0xE0;
    public const byte Magic1 = 0x35;
    public const byte Magic2 = 0xBB;

    /// <summary>Status / battery command.</summary>
    public const byte StatusCommand = 0x00;

    /// <summary>Report length in bytes including the report id byte.</summary>
    public const int ReportLength = 64;

    /// <summary>Shortest frame that can carry a report id, the magic and a length.</summary>
    private const int MinimumFrameLength = 5;

    /// <summary>Length of the status payload: echo, validity flag, percentage, charging flag.</summary>
    private const int MinimumStatusPayloadLength = 3;

    public static byte[] BuildStatusRequest(int outputReportLength, byte reportId = ReportIdD0)
    {
        if (outputReportLength < MinimumFrameLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(outputReportLength),
                outputReportLength,
                "The HECATE JL report must be at least five bytes long.");
        }

        var frame = new byte[outputReportLength];
        frame[0] = reportId;
        frame[1] = Magic1;
        frame[2] = Magic2;
        frame[3] = 1;
        frame[4] = StatusCommand;
        return frame;
    }

    /// <summary>
    /// True when the reply belongs to the 35 BB family and echoes the status
    /// command, regardless of whether the payload is valid.
    /// </summary>
    public static bool IsStatusFrame(ReadOnlySpan<byte> reply)
    {
        if (reply.Length < MinimumFrameLength)
        {
            return false;
        }

        return IsKnownReportId(reply[0])
            && reply[1] == Magic1
            && reply[2] == Magic2
            && reply[3] >= 1
            && reply[4] == StatusCommand;
    }

    /// <summary>
    /// Parses a status reply. Returns false for unrelated frames, for the
    /// all-zero "receiver has no headset link" answer, and for percentages above
    /// 100 so that a dead link can never be shown as "0%".
    /// </summary>
    public static bool TryParseBattery(ReadOnlySpan<byte> reply, out HecateBatteryReading reading)
    {
        reading = default;
        if (!IsStatusFrame(reply)
            || reply.Length < 8
            || reply[3] < MinimumStatusPayloadLength
            || reply[5] == 0)
        {
            return false;
        }

        var percentage = reply[6];
        if (percentage > 100)
        {
            return false;
        }

        reading = new HecateBatteryReading(percentage, reply[7] != 0, null);
        return true;
    }

    public static bool IsKnownReportId(byte reportId) =>
        reportId is ReportIdD0 or ReportIdE0;
}
