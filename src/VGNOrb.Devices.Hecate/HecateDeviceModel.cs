namespace VGNOrb.Devices.Hecate;

/// <summary>
/// A HECATE (Edifier Gaming) connection variant from the vendor device table:
/// one product ID, the wired or 2.4G receiver form, and the vendor HID collection
/// that carries the command channel.
/// </summary>
/// <param name="Id">Vendor device id, e.g. <c>g3max</c>.</param>
/// <param name="DisplayName">Localized product name from the vendor device table.</param>
/// <param name="VendorId">USB vendor id; all battery-capable HECATE devices are 0x35BB.</param>
/// <param name="ProductId">USB product id for this wired / receiver variant.</param>
/// <param name="Wireless">True for the 2.4G receiver variant.</param>
/// <param name="Channel">
/// Case-insensitive substring of the command collection path taken from
/// <c>hid_path_feature</c> (for example <c>mi_03&amp;col03</c>); null when the
/// vendor table leaves the channel unspecified.
/// </param>
/// <param name="ProtocolHint">
/// Protocol family implied by the vendor <c>api.provider</c> value. It is only a
/// hint: the effective protocol comes from the HID report sizes of the collection
/// because those are measurable on the connected hardware.
/// </param>
public sealed record HecateDeviceModel(
    string Id,
    string DisplayName,
    int VendorId,
    int ProductId,
    bool Wireless,
    string? Channel,
    HecateProtocolFamily ProtocolHint);

/// <summary>
/// Wire protocols used by the HECATE battery path.
/// </summary>
public enum HecateProtocolFamily
{
    /// <summary>Not identified yet; the endpoint is unusable for battery reads.</summary>
    Unknown = 0,

    /// <summary>
    /// 17-byte reports with report id 0x08 and the <c>0x55 - sum</c> checksum
    /// (vendor <c>HIDUsb.dll</c> family, <c>api.provider = hid_usb</c>).
    /// </summary>
    HidUsbReport17 = 1,

    /// <summary>
    /// 64-byte reports with report id 0xD0 (or 0xE0) and the <c>35 BB</c> magic
    /// (JL-style family, <c>api.provider = thx / c_media / cm_xear</c>).
    /// </summary>
    JlReport64 = 2
}
