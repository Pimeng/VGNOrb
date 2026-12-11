namespace VGNOrb.Devices.Hecate;

/// <summary>
/// One HID interface collection of a battery-capable HECATE device, as reported by
/// HidSharp. A physical headset or receiver exposes several collections; only the
/// vendor collection (<c>usagePage = 0xFF02</c>) with a usable output report can
/// carry the command channel.
/// </summary>
public readonly record struct HecateHidEndpoint(
    string DevicePath,
    int VendorId,
    int ProductId,
    ushort UsagePage,
    int InputReportLength,
    int OutputReportLength,
    string? ProductName);

/// <summary>
/// The ordered command-channel candidates for one HECATE device: the endpoint
/// picked from the vendor table first, followed by other collections of the same
/// receiver and, last, the sibling wired / wireless connection variant so a
/// headset that is linked through the other connection can still be read.
/// </summary>
public sealed record HecateDeviceBinding(
    HecateDeviceModel Model,
    HecateProtocolFamily Protocol,
    IReadOnlyList<HecateHidEndpoint> Endpoints)
{
    /// <summary>The preferred command collection.</summary>
    public HecateHidEndpoint Primary => Endpoints[0];
}
