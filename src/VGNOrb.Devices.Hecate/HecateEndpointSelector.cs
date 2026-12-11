namespace VGNOrb.Devices.Hecate;

/// <summary>
/// Picks the HID collection that carries the HECATE command channel. The effective
/// protocol is derived from the collection's report sizes (the vendor table only
/// provides a hint), and the vendor table's <c>hid_path_feature</c> substring picks
/// the collection inside the composite device. Both signals were validated on a
/// G3 MAX receiver (<c>35BB/A226</c>, collection <c>mi_03&amp;col03</c>, 64-byte reports).
/// </summary>
public static class HecateEndpointSelector
{
    /// <summary>Vendor-defined usage page shared by every battery-capable collection.</summary>
    public const ushort VendorUsagePage = 0xFF02;

    /// <summary>Minimum input report length needed to hold one reply payload.</summary>
    private const int MinimumJlInputLength = 8;

    /// <summary>
    /// Classifies a collection by its report sizes: 64-byte reports are the JL
    /// protocol, 17-byte reports are the vendor HIDUsb protocol. Anything else
    /// (including the user-control collection, which has no output report) is
    /// treated as unusable.
    /// </summary>
    public static HecateProtocolFamily ResolveProtocol(HecateHidEndpoint endpoint)
    {
        if (endpoint.UsagePage != VendorUsagePage || endpoint.OutputReportLength <= 0)
        {
            return HecateProtocolFamily.Unknown;
        }

        if (endpoint.OutputReportLength >= HecateJlProtocol.ReportLength
            && endpoint.InputReportLength >= MinimumJlInputLength)
        {
            return HecateProtocolFamily.JlReport64;
        }

        if (endpoint.OutputReportLength == HecateHidUsbProtocol.ReportLength
            && endpoint.InputReportLength >= HecateHidUsbProtocol.ReportLength)
        {
            return HecateProtocolFamily.HidUsbReport17;
        }

        return HecateProtocolFamily.Unknown;
    }

    /// <summary>
    /// Selects the command collection for one model, or null when no collection of
    /// the composite device is usable. The vendor channel wins; otherwise the
    /// protocol hint (from <c>api.provider</c>) and finally enumeration order decide.
    /// </summary>
    public static HecateDeviceBinding? Select(
        IReadOnlyList<HecateHidEndpoint> endpoints,
        HecateDeviceModel model)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(model);

        var usable = new List<HecateHidEndpoint>(endpoints.Count);
        foreach (var endpoint in endpoints)
        {
            if (ResolveProtocol(endpoint) != HecateProtocolFamily.Unknown)
            {
                usable.Add(endpoint);
            }
        }

        if (usable.Count == 0)
        {
            return null;
        }

        HecateHidEndpoint primary;
        var channelMatch = FindChannelMatch(usable, model.Channel);
        var hintMatch = FindByHint(usable, model.ProtocolHint);
        if (channelMatch is { } matched)
        {
            primary = matched;
        }
        else if (hintMatch is { } hinted)
        {
            primary = hinted;
        }
        else
        {
            primary = usable[0];
        }

        var protocol = ResolveProtocol(primary);
        if (protocol == HecateProtocolFamily.Unknown)
        {
            return null;
        }

        var ordered = new List<HecateHidEndpoint>(usable.Count) { primary };
        foreach (var endpoint in usable)
        {
            if (endpoint.Equals(primary)
                || ordered.Contains(endpoint)
                || ResolveProtocol(endpoint) != protocol)
            {
                continue;
            }

            ordered.Add(endpoint);
        }

        return new HecateDeviceBinding(model, protocol, ordered);
    }

    private static HecateHidEndpoint? FindChannelMatch(
        List<HecateHidEndpoint> endpoints,
        string? channel)
    {
        if (string.IsNullOrWhiteSpace(channel))
        {
            return null;
        }

        foreach (var endpoint in endpoints)
        {
            if (endpoint.DevicePath.Contains(channel, StringComparison.OrdinalIgnoreCase))
            {
                return endpoint;
            }
        }

        return null;
    }

    private static HecateHidEndpoint? FindByHint(
        List<HecateHidEndpoint> endpoints,
        HecateProtocolFamily hint)
    {
        if (hint == HecateProtocolFamily.Unknown)
        {
            return null;
        }

        foreach (var endpoint in endpoints)
        {
            if (ResolveProtocol(endpoint) == hint)
            {
                return endpoint;
            }
        }

        return null;
    }
}
