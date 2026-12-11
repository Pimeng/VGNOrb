using HidSharp;
using VGNOrb.Core.Devices;

namespace VGNOrb.Devices.Hecate;

/// <summary>
/// Finds battery-capable HECATE headsets and receivers (vendor id <c>0x35BB</c>).
/// A physical device exposes several HID collections; only the vendor collection
/// with a usable output report can carry the command channel, so the vendor table
/// channel (<c>hid_path_feature</c>) selects the collection and the report sizes
/// decide whether the JL 64-byte or the HIDUsb 17-byte protocol is spoken.
/// </summary>
public sealed class HecateDeviceDiscoveryService : IDeviceDiscoveryService
{
    public const string DeviceIdPrefix = "hecate:";

    private const string ProductNamePrefix = "HECATE";

    public Task<IReadOnlyList<DeviceDescriptor>> DiscoverAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<DeviceDescriptor> result = DiscoverCore();
        return Task.FromResult(result);
    }

    public async Task<IDevice> ConnectAsync(
        DeviceDescriptor descriptor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        cancellationToken.ThrowIfCancellationRequested();

        if (!descriptor.Id.StartsWith(DeviceIdPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException("设备描述不属于 HECATE 发现服务。", nameof(descriptor));
        }

        var devicePath = descriptor.Id[DeviceIdPrefix.Length..];
        var snapshot = EnumerateSnapshot();
        var endpoint = FindEndpoint(snapshot, devicePath);
        if (endpoint is null)
        {
            throw new InvalidOperationException("HECATE 设备已断开，请重新发现设备。");
        }

        var protocol = HecateEndpointSelector.ResolveProtocol(endpoint.Value);
        if (protocol == HecateProtocolFamily.Unknown)
        {
            throw new InvalidOperationException("HECATE 设备的 HID 报文格式无法识别。");
        }

        var models = HecateDeviceCatalog.Find(endpoint.Value.VendorId, endpoint.Value.ProductId);
        if (models.Count == 0)
        {
            throw new InvalidOperationException("HECATE 设备型号不在支持列表中。");
        }

        var model = SelectModel(models, endpoint.Value);
        var ordered = OrderEndpoints(snapshot.Endpoints, model, endpoint.Value, protocol);

        if (!snapshot.Devices.TryGetValue(endpoint.Value.DevicePath, out var primary))
        {
            throw new InvalidOperationException("HECATE 设备已断开，请重新发现设备。");
        }

        var alternates = new List<HidDevice>(ordered.Count - 1);
        for (var index = 1; index < ordered.Count; index++)
        {
            if (snapshot.Devices.TryGetValue(ordered[index].DevicePath, out var alternate))
            {
                alternates.Add(alternate);
            }
        }

        var device = new HecateHidDevice(descriptor, model, protocol, primary, alternates);
        try
        {
            await device.ConnectAsync(cancellationToken).ConfigureAwait(false);
            return device;
        }
        catch
        {
            await device.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static List<DeviceDescriptor> DiscoverCore()
    {
        var snapshot = EnumerateSnapshot();
        var chosen = new Dictionary<string, (HecateDeviceBinding Binding, DeviceDescriptor Descriptor)>(
            StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        foreach (var group in snapshot.Endpoints.GroupBy(endpoint => (endpoint.VendorId, endpoint.ProductId)))
        {
            var models = HecateDeviceCatalog.Find(group.Key.VendorId, group.Key.ProductId);
            if (models.Count == 0)
            {
                continue;
            }

            var endpoints = group.ToArray();
            HecateDeviceBinding? binding = null;
            foreach (var model in models)
            {
                binding = HecateEndpointSelector.Select(endpoints, model);
                if (binding is not null)
                {
                    break;
                }
            }

            if (binding is null)
            {
                continue;
            }

            var descriptor = new DeviceDescriptor(
                DeviceIdPrefix + binding.Primary.DevicePath,
                ReadDisplayName(binding),
                binding.Model.Wireless ? "USB HID · 2.4G" : "USB HID",
                DeviceKind.Headset,
                VgnBatterySmoothing: false);

            // A headset can be plugged in by cable while its 2.4G receiver is also
            // present; both report the same model id, so keep a single row and prefer
            // the receiver.
            if (chosen.TryGetValue(binding.Model.Id, out var existing))
            {
                if (binding.Model.Wireless && !existing.Binding.Model.Wireless)
                {
                    chosen[binding.Model.Id] = (binding, descriptor);
                }

                continue;
            }

            chosen.Add(binding.Model.Id, (binding, descriptor));
            order.Add(binding.Model.Id);
        }

        var descriptors = new List<DeviceDescriptor>(order.Count);
        foreach (var modelId in order)
        {
            descriptors.Add(chosen[modelId].Descriptor);
        }

        return descriptors;
    }

    private static HidSnapshot EnumerateSnapshot()
    {
        HidDevice[] devices;
        try
        {
            devices = DeviceList.Local.GetHidDevices().ToArray();
        }
        catch (Exception)
        {
            return HidSnapshot.Empty;
        }

        var endpoints = new List<HecateHidEndpoint>();
        var hidDevices = new Dictionary<string, HidDevice>(StringComparer.OrdinalIgnoreCase);
        foreach (var device in devices)
        {
            if (device.VendorID != HecateDeviceCatalog.VendorId
                || !HecateDeviceCatalog.IsBatteryCapableProduct(device.VendorID, device.ProductID))
            {
                continue;
            }

            if (TryDescribe(device) is not { } endpoint)
            {
                continue;
            }

            endpoints.Add(endpoint);
            hidDevices[endpoint.DevicePath] = device;
        }

        return new HidSnapshot(endpoints, hidDevices);
    }

    private static HecateHidEndpoint? TryDescribe(HidDevice device)
    {
        try
        {
            var outputLength = device.GetMaxOutputReportLength();
            if (outputLength <= 0)
            {
                return null;
            }

            var usagePage = ReadUsagePage(device);
            if (usagePage != HecateEndpointSelector.VendorUsagePage)
            {
                return null;
            }

            return new HecateHidEndpoint(
                device.DevicePath,
                device.VendorID,
                device.ProductID,
                usagePage,
                device.GetMaxInputReportLength(),
                outputLength,
                ReadProductName(device));
        }
        catch (Exception)
        {
            // A collection that is being removed or whose descriptor cannot be read
            // must not take down discovery of the other devices.
            return null;
        }
    }

    private static ushort ReadUsagePage(HidDevice device)
    {
        var descriptor = device.GetReportDescriptor();
        foreach (var item in descriptor.DeviceItems)
        {
            foreach (var usage in item.Usages.GetAllValues())
            {
                if ((Convert.ToUInt32(usage) >> 16) == HecateEndpointSelector.VendorUsagePage)
                {
                    return HecateEndpointSelector.VendorUsagePage;
                }
            }
        }

        return 0;
    }

    private static string? ReadProductName(HidDevice device)
    {
        try
        {
            return device.GetProductName();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ReadDisplayName(HecateDeviceBinding binding)
    {
        foreach (var endpoint in binding.Endpoints)
        {
            if (endpoint.ProductName is { Length: > 0 } name
                && name.StartsWith(ProductNamePrefix, StringComparison.OrdinalIgnoreCase))
            {
                return name.Trim();
            }
        }

        return binding.Model.DisplayName;
    }

    private static HecateDeviceModel SelectModel(
        IReadOnlyList<HecateDeviceModel> models,
        HecateHidEndpoint endpoint)
    {
        foreach (var model in models)
        {
            if (!string.IsNullOrWhiteSpace(model.Channel)
                && endpoint.DevicePath.Contains(model.Channel, StringComparison.OrdinalIgnoreCase))
            {
                return model;
            }
        }

        return models[0];
    }

    private static List<HecateHidEndpoint> OrderEndpoints(
        IReadOnlyList<HecateHidEndpoint> endpoints,
        HecateDeviceModel model,
        HecateHidEndpoint primary,
        HecateProtocolFamily protocol)
    {
        var ordered = new List<HecateHidEndpoint>(endpoints.Count) { primary };

        // Other collections of the same receiver first.
        foreach (var endpoint in endpoints)
        {
            if (endpoint.Equals(primary)
                || endpoint.VendorId != primary.VendorId
                || endpoint.ProductId != primary.ProductId
                || HecateEndpointSelector.ResolveProtocol(endpoint) != protocol)
            {
                continue;
            }

            ordered.Add(endpoint);
        }

        // Then the sibling wired / receiver variant of the same model: when the
        // headset is linked through the other connection, this is where it answers.
        foreach (var endpoint in endpoints)
        {
            if (ordered.Contains(endpoint)
                || endpoint.VendorId != model.VendorId
                || HecateEndpointSelector.ResolveProtocol(endpoint) != protocol)
            {
                continue;
            }

            var siblingModels = HecateDeviceCatalog.Find(endpoint.VendorId, endpoint.ProductId);
            var isSibling = false;
            foreach (var siblingModel in siblingModels)
            {
                if (string.Equals(siblingModel.Id, model.Id, StringComparison.OrdinalIgnoreCase))
                {
                    isSibling = true;
                    break;
                }
            }

            if (isSibling)
            {
                ordered.Add(endpoint);
            }
        }

        return ordered;
    }

    private static HecateHidEndpoint? FindEndpoint(HidSnapshot snapshot, string devicePath)
    {
        foreach (var endpoint in snapshot.Endpoints)
        {
            if (string.Equals(endpoint.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase))
            {
                return endpoint;
            }
        }

        return null;
    }

    private readonly record struct HidSnapshot(
        IReadOnlyList<HecateHidEndpoint> Endpoints,
        IReadOnlyDictionary<string, HidDevice> Devices)
    {
        public static HidSnapshot Empty { get; } = new(
            Array.Empty<HecateHidEndpoint>(),
            new Dictionary<string, HidDevice>(StringComparer.OrdinalIgnoreCase));
    }
}
