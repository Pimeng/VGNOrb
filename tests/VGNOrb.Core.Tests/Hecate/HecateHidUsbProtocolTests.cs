using VGNOrb.Devices.Hecate;

namespace VGNOrb.Core.Tests.Hecate;

/// <summary>
/// Regression tests for the 17-byte HIDUsb-family HECATE report. The request frame is
/// the one documented by the reverse-engineering handoff (HIDUsb.dll
/// <c>UsbMouseC_GetBatteryLevel</c>); no reply capture was available for this family,
/// so the reply layout is exercised with a frame built from the same documented rules.
/// </summary>
public sealed class HecateHidUsbProtocolTests
{
    // Documented battery query for the mouse/headset form of the 17-byte protocol.
    private const string DocumentedRequest = "0804000000000000000000000000000049";

    [Fact]
    public void BuildBatteryRequest_MatchesDocumentedFrame()
    {
        var request = HecateHidUsbProtocol.BuildBatteryRequest();

        Assert.Equal(HecateHidUsbProtocol.ReportLength, request.Length);
        Assert.Equal(DocumentedRequest, Convert.ToHexString(request));
        Assert.True(HecateHidUsbProtocol.HasValidFrame(request));
    }

    [Fact]
    public void BuildBatteryRequest_AllBytesSumToChecksumTarget()
    {
        var request = HecateHidUsbProtocol.BuildBatteryRequest();

        var sum = request.Sum(value => value);
        Assert.Equal(HecateHidUsbProtocol.ChecksumTarget, (byte)(sum & 0xFF));
    }

    [Fact]
    public void TryParseBattery_ParsesDocumentedReplyLayout()
    {
        var reply = CreateReply(percentage: 100, charging: true, millivolts: 4182);

        var parsed = HecateHidUsbProtocol.TryParseBattery(reply, out var reading);

        Assert.True(parsed);
        Assert.Equal(100, reading.Percentage);
        Assert.True(reading.IsCharging);
        Assert.Equal(4182, reading.VoltageMillivolts);
        Assert.True(HecateHidUsbProtocol.HasValidFrame(reply));
    }

    [Fact]
    public void TryParseBattery_ParsesDischargingReading()
    {
        var reply = CreateReply(percentage: 42, charging: false, millivolts: 3760);

        var parsed = HecateHidUsbProtocol.TryParseBattery(reply, out var reading);

        Assert.True(parsed);
        Assert.Equal(42, reading.Percentage);
        Assert.False(reading.IsCharging);
        Assert.Equal(3760, reading.VoltageMillivolts);
    }

    [Fact]
    public void TryParseBattery_RejectsCorruptedChecksum()
    {
        var reply = CreateReply(percentage: 100, charging: true, millivolts: 4182);
        reply[^1] ^= 0xFF;

        Assert.False(HecateHidUsbProtocol.HasValidFrame(reply));
        Assert.False(HecateHidUsbProtocol.TryParseBattery(reply, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsAnotherCommandEcho()
    {
        var reply = CreateReply(percentage: 100, charging: true, millivolts: 4182);
        reply[1] = 0x0A;
        reply[^1] = HecateHidUsbProtocol.ComputeChecksum(reply.AsSpan(0, 16));

        Assert.False(HecateHidUsbProtocol.TryParseBattery(reply, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsZeroVoltage()
    {
        var reply = CreateReply(percentage: 100, charging: false, millivolts: 0);

        Assert.False(HecateHidUsbProtocol.TryParseBattery(reply, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsPercentageAboveOneHundred()
    {
        var reply = CreateReply(percentage: 101, charging: false, millivolts: 4000);

        Assert.False(HecateHidUsbProtocol.TryParseBattery(reply, out _));
    }

    [Fact]
    public void TryParseBattery_RejectsWrongReportId()
    {
        var reply = CreateReply(percentage: 100, charging: true, millivolts: 4182);
        reply[0] = 0x09;

        Assert.False(HecateHidUsbProtocol.TryParseBattery(reply, out _));
    }

    private static byte[] CreateReply(int percentage, bool charging, int millivolts)
    {
        var reply = new byte[HecateHidUsbProtocol.ReportLength];
        reply[0] = HecateHidUsbProtocol.ReportId;
        reply[1] = HecateHidUsbProtocol.BatteryCommand;
        reply[6] = (byte)percentage;
        reply[7] = charging ? (byte)1 : (byte)0;
        reply[8] = (byte)(millivolts >> 8);
        reply[9] = (byte)(millivolts & 0xFF);
        reply[^1] = HecateHidUsbProtocol.ComputeChecksum(reply.AsSpan(0, HecateHidUsbProtocol.ReportLength - 1));
        return reply;
    }
}
