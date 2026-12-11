namespace VGNOrb.Core.Devices;

/// <summary>
/// The descriptor returned by discovery and handed to the discovery service when
/// connecting. <paramref name="VgnBatterySmoothing"/> keeps the VGN HUB display
/// smoothing (voltage curve, 1%/10s ramp, persisted level) for the families that
/// need it; devices that already report a finished percentage — the HECATE
/// headsets — set it to false to display the reading as-is.
/// </summary>
public sealed record DeviceDescriptor(
    string Id,
    string DisplayName,
    string Transport,
    DeviceKind Kind = DeviceKind.Unknown,
    bool VgnBatterySmoothing = true);
