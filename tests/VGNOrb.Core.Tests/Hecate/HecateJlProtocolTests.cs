using VGNOrb.Devices.Hecate;

namespace VGNOrb.Core.Tests.Hecate;

/// <summary>
/// Regression tests for the 64-byte JL-family HECATE status report. The request and
/// reply frames were captured from a physically connected HECATE G3 MAX receiver
/// (VID_35BB&amp;PID_A226, collection MI_03&amp;Col03) with the hidapi proxy from the
/// reverse-engineering handoff.
/// </summary>
public sealed class HecateJlProtocolTests
{
    // W n=5  d0 35 bb 01 00
    private const string CapturedRequestPrefix = "D035BB0100";

    // R n=64 d0 35 bb 0a 00 01 64 01 01 02 04 01 02 02 00 ...
    // [5] = valid flag, [6] = 0x64 = 100%, [7] = 1 charging.
    private const string CapturedChargingReply = "D035BB0A0001640101020401020200";

    // Same frame with the charging flag cleared (handoff capture, headset off the charger).
    private const string CapturedDischargingReply = "D035BB0A0001640001020401020200";

    // R n=64 d0 35 bb 01 00 00 ...
    // Acknowledgement for an unknown command, also the all-zero payload the receiver
    // sends when it has no link to the headset: never a valid reading.
    private const string CapturedEmptyAck = "D035BB0100";

    [Fact]
    public void BuildStatusRequest_MatchesCapturedHardwareRequest()
    {
        var request = HecateJlProtocol.BuildStatusRequest(HecateJlProtocol.ReportLength);

        Assert.Equal(HecateJlProtocol.ReportLength, request.Length);
        Assert.Equal(CapturedRequestPrefix, Convert.ToHexString(request.AsSpan(0, 5)));
        Assert.All(request[5..], value => Assert.Equal(0, value));
    }

    [Fact]
    public void BuildStatusRequest_FillsTheReportLengthReportedByWindows()
    {
        var request = HecateJlProtocol.BuildStatusRequest(65);

        Assert.Equal(65, request.Length);
        Assert.Equal(CapturedRequestPrefix, Convert.ToHexString(request.AsSpan(0, 5)));
    }

    [Fact]
    public void BuildStatusRequest_SupportsTheAlternateReportId()
    {
        var request = HecateJlProtocol.BuildStatusRequest(
            HecateJlProtocol.ReportLength,
            HecateJlProtocol.ReportIdE0);

        Assert.Equal(0xE0, request[0]);
        Assert.Equal(CapturedRequestPrefix[2..], Convert.ToHexString(request.AsSpan(1, 4)));
    }

    [Fact]
    public void BuildStatusRequest_RejectsTooShortReport()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => HecateJlProtocol.BuildStatusRequest(4));
    }

    [Fact]
    public void TryParseBattery_ParsesCapturedChargingReply()
    {
        var report = CreateReport(CapturedChargingReply);

        var parsed = HecateJlProtocol.TryParseBattery(report, out var reading);

        Assert.True(parsed);
        Assert.Equal(100, reading.Percentage);
        Assert.True(reading.IsCharging);
        Assert.Null(reading.VoltageMillivolts);
    }

    [Fact]
    public void TryParseBattery_ParsesCapturedDischargingReply()
    {
        var report = CreateReport(CapturedDischargingReply);

        var parsed = HecateJlProtocol.TryParseBattery(report, out var reading);

        Assert.True(parsed);
        Assert.Equal(100, reading.Percentage);
        Assert.False(reading.IsCharging);
    }

    [Fact]
    public void TryParseBattery_AcceptsAValidZeroPercentReading()
    {
        // Valid flag set, empty battery: the receiver linked to the headset and the
        // headset really reports 0%.
        var report = CreateReport("D035BB0A0001000001020401020200");

        var parsed = HecateJlProtocol.TryParseBattery(report, out var reading);

        Assert.True(parsed);
        Assert.Equal(0, reading.Percentage);
    }

    [Fact]
    public void TryParseBattery_RejectsTheEmptyLinkDownAck()
    {
        var report = CreateReport(CapturedEmptyAck);

        Assert.True(HecateJlProtocol.IsStatusFrame(report));
        Assert.False(HecateJlProtocol.TryParseBattery(report, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsWrongMagic()
    {
        var report = CreateReport("D035BC0A0001640101020401020200");

        Assert.False(HecateJlProtocol.TryParseBattery(report, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsAnotherCommandEcho()
    {
        var report = CreateReport("D035BB0A0201640101020401020200");

        Assert.False(HecateJlProtocol.TryParseBattery(report, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsTruncatedReply()
    {
        var report = Convert.FromHexString("D035BB0A000164");

        Assert.False(HecateJlProtocol.TryParseBattery(report, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsPercentageAboveOneHundred()
    {
        var report = CreateReport("D035BB0A0001650001020401020200");

        Assert.False(HecateJlProtocol.TryParseBattery(report, out _));
    }

    [Fact]
    public void TryParseBattery_AcceptsTheAlternateReportIdReply()
    {
        var report = CreateReport("E035BB0A0001640001020401020200");

        var parsed = HecateJlProtocol.TryParseBattery(report, out var reading);

        Assert.True(parsed);
        Assert.Equal(100, reading.Percentage);
    }

    [Fact]
    public void IsStatusFrame_DetectsLinkDownAcknowledgements()
    {
        Assert.True(HecateJlProtocol.IsStatusFrame(CreateReport(CapturedEmptyAck)));
        Assert.False(HecateJlProtocol.IsStatusFrame(CreateReport("D035BB0A0201640001020401020200")));
        Assert.False(HecateJlProtocol.IsStatusFrame(Convert.FromHexString("080400")));
    }

    private static byte[] CreateReport(string head)
    {
        var report = new byte[HecateJlProtocol.ReportLength];
        Convert.FromHexString(head).CopyTo(report, 0);
        return report;
    }
}
