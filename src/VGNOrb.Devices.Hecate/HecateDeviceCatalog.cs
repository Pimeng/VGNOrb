namespace VGNOrb.Devices.Hecate;

/// <summary>
/// Battery-capable HECATE models extracted from the vendor device table
/// (<c>data/devices/*.json</c>, <c>support_battery = true</c>). Generated from the
/// reverse-engineering handoff in <c>temp/handoff/docs/devices.csv</c>; rows whose
/// product id is 0 are placeholders that cannot be matched and are omitted.
/// </summary>
public static class HecateDeviceCatalog
{
    /// <summary>USB vendor id shared by every HECATE audio device and receiver.</summary>
    public const int VendorId = 0x35BB;

    /// <summary>All battery-capable connection variants, in vendor table order.</summary>
    public static readonly IReadOnlyList<HecateDeviceModel> All =
    [
        new("g3mpro_upgrades", "HECATE G3M PRO升级版", 0x35BB, 0xD3FC, false, null, HecateProtocolFamily.HidUsbReport17),
        new("g3mpro_upgrades", "HECATE G3M PRO升级版", 0x35BB, 0xD3FB, true, null, HecateProtocolFamily.HidUsbReport17),
        new("g5max", "HECATE G5 MAX无线版", 0x35BB, 0xA211, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g5max", "HECATE G5 MAX无线版", 0x35BB, 0xA00B, true, "mi_03&col03", HecateProtocolFamily.JlReport64),
        new("g5mpro", "HECATE G5M PRO", 0x35BB, 0xD012, false, null, HecateProtocolFamily.HidUsbReport17),
        new("g5mpro", "HECATE G5M PRO", 0x35BB, 0xD013, true, null, HecateProtocolFamily.HidUsbReport17),
        new("g3wirelessthx", "HECATE G3无线版", 0x35BB, 0xA21F, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g3wirelessthx", "HECATE G3无线版", 0x35BB, 0xA220, true, "mi_03&col03", HecateProtocolFamily.JlReport64),
        new("g2mpro", "HECATE G2M PRO", 0x35BB, 0xD010, false, null, HecateProtocolFamily.HidUsbReport17),
        new("g2mpro", "HECATE G2M PRO", 0x35BB, 0xD011, true, null, HecateProtocolFamily.HidUsbReport17),
        new("g3max", "HECATE G3 MAX无线版", 0x35BB, 0xA225, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g3max", "HECATE G3 MAX无线版", 0x35BB, 0xA226, true, "mi_03&col03", HecateProtocolFamily.JlReport64),
        new("gx03", "HECATE GX03 ULTRA", 0x35BB, 0xA217, true, "mi_04&col03", HecateProtocolFamily.Unknown),
        new("g5multra", "HECATE G5M ULTRA", 0x35BB, 0xD016, false, null, HecateProtocolFamily.HidUsbReport17),
        new("g5multra", "HECATE G5M ULTRA", 0x35BB, 0xD017, true, null, HecateProtocolFamily.HidUsbReport17),
        new("g3maxdock", "HECATE G3 MAX底座版", 0x35BB, 0xA22A, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g3maxdock", "HECATE G3 MAX底座版", 0x35BB, 0xA22B, true, "mi_03&col03", HecateProtocolFamily.JlReport64),
        new("g4maxdock", "HECATE G4 MAX底座版", 0x35BB, 0xA22C, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g4maxdock", "HECATE G4 MAX底座版", 0x35BB, 0xA22D, true, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("gx05", "HECATE GX05 大师版", 0x35BB, 0xA221, true, "mi_04&col03", HecateProtocolFamily.Unknown),
        new("v3maxdock", "HECATE V3 MAX底座版", 0x35BB, 0xA234, false, "mi_03&col02", HecateProtocolFamily.Unknown),
        new("v3maxdock", "HECATE V3 MAX底座版", 0x35BB, 0xA235, true, "mi_03&col03", HecateProtocolFamily.Unknown),
        new("g5maxdock", "HECATE G5 MAX底座版", 0x35BB, 0xA229, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g5maxdock", "HECATE G5 MAX底座版", 0x35BB, 0xA228, true, "mi_04&col03", HecateProtocolFamily.JlReport64),
        new("v5maxdock", "HECATE V5 MAX底座版", 0x35BB, 0xA232, false, "mi_03&col02", HecateProtocolFamily.Unknown),
        new("v5maxdock", "HECATE V5 MAX底座版", 0x35BB, 0xA233, true, "mi_04&col03", HecateProtocolFamily.Unknown),
        new("g5maxv2", "HECATE G5 MAX无线版", 0x35BB, 0xA23E, false, "mi_03&col02", HecateProtocolFamily.JlReport64),
        new("g5maxv2", "HECATE G5 MAX无线版", 0x35BB, 0xA23F, true, "mi_04&col03", HecateProtocolFamily.JlReport64),
        new("g2maxwireless", "HECATE G2 MAX无线版", 0x35BB, 0xA238, false, "mi_03&col03", HecateProtocolFamily.Unknown),
        new("g2maxwireless", "HECATE G2 MAX无线版", 0x35BB, 0xA239, true, "mi_03&col02", HecateProtocolFamily.Unknown),
        new("g3multra", "HECATE G3M ULTRA", 0x35BB, 0xD018, false, null, HecateProtocolFamily.HidUsbReport17),
        new("g3multra", "HECATE G3M ULTRA", 0x35BB, 0xD3FB, true, null, HecateProtocolFamily.HidUsbReport17)
    ];

    /// <summary>
    /// Returns the connection variants for one USB product id, in vendor table
    /// order. A single product id can map to more than one model (0xD3FB is shared
    /// by the G3M PRO and G3M ULTRA device tables), so callers must not assume a
    /// one-to-one mapping.
    /// </summary>
    public static IReadOnlyList<HecateDeviceModel> Find(int vendorId, int productId)
    {
        var matches = new List<HecateDeviceModel>();
        foreach (var model in All)
        {
            if (model.VendorId == vendorId && model.ProductId == productId)
            {
                matches.Add(model);
            }
        }

        return matches;
    }

    /// <summary>True when the USB product id belongs to a battery-capable model.</summary>
    public static bool IsBatteryCapableProduct(int vendorId, int productId) =>
        Find(vendorId, productId).Count > 0;
}
