using VGNOrb.Devices.Hecate;

namespace VGNOrb.Core.Tests.Hecate;

/// <summary>
/// The selector is the part of discovery that decides which HID collection carries the
/// command channel. It is exercised with synthetic collections shaped exactly like the
/// ones Windows exposes for the validated G3 MAX receiver.
/// </summary>
public sealed class HecateEndpointSelectorTests
{
    [Fact]
    public void Select_PicksTheChannelCollectionOfTheValidatedReceiver()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA226).Single();
        var endpoints = new[]
        {
            Endpoint("Col01", 0x000C, input: 3, output: 0),
            Endpoint("Col02", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64),
            Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64),
            Endpoint("Col04", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64)
        };

        var binding = HecateEndpointSelector.Select(endpoints, model);

        Assert.NotNull(binding);
        Assert.Equal(HecateProtocolFamily.JlReport64, binding.Protocol);
        Assert.Contains("mi_03&col03", binding.Primary.DevicePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, binding.Endpoints.Count);
        Assert.Equal(binding.Primary, binding.Endpoints[0]);
    }

    [Fact]
    public void Select_HonoursTheWiredChannelOfTheSameModel()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA225).Single();
        var endpoints = new[]
        {
            Endpoint("Col02", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64),
            Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64)
        };

        var binding = HecateEndpointSelector.Select(endpoints, model);

        Assert.NotNull(binding);
        Assert.Contains("col02", binding.Primary.DevicePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Select_UsesTheProviderHintWhenTheVendorTableHasNoChannel()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xD010).Single();
        var endpoints = new[]
        {
            Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64),
            Endpoint("Col05", HecateEndpointSelector.VendorUsagePage, input: 17, output: 17)
        };

        var binding = HecateEndpointSelector.Select(endpoints, model);

        Assert.NotNull(binding);
        Assert.Equal(HecateProtocolFamily.HidUsbReport17, binding.Protocol);
        Assert.Equal(17, binding.Primary.OutputReportLength);
    }

    [Fact]
    public void Select_TrustsTheReportSizesOverTheProviderHint()
    {
        // A model whose vendor table says hid_usb but whose collection reports 64-byte
        // reports must use the JL protocol: the report size is measurable.
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xD010).Single();
        var endpoints = new[]
        {
            Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64)
        };

        var binding = HecateEndpointSelector.Select(endpoints, model);

        Assert.NotNull(binding);
        Assert.Equal(HecateProtocolFamily.JlReport64, binding.Protocol);
    }

    [Fact]
    public void Select_FallsBackWhenTheVendorChannelIsNotPresent()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA226).Single();
        var endpoints = new[]
        {
            Endpoint("Col02", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64)
        };

        var binding = HecateEndpointSelector.Select(endpoints, model);

        Assert.NotNull(binding);
        Assert.Contains("col02", binding.Primary.DevicePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Select_RejectsCollectionsWithoutAVendorOutputReport()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA226).Single();
        var endpoints = new[]
        {
            Endpoint("Col01", 0x000C, input: 3, output: 0),
            Endpoint("Col02", HecateEndpointSelector.VendorUsagePage, input: 64, output: 0)
        };

        Assert.Null(HecateEndpointSelector.Select(endpoints, model));
    }

    [Fact]
    public void Select_RejectsAnEmptyCollectionSet()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA226).Single();

        Assert.Null(HecateEndpointSelector.Select([], model));
    }

    [Fact]
    public void Select_KeepsOnlyAlternatesThatSpeakTheSameProtocol()
    {
        var model = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA226).Single();
        var endpoints = new[]
        {
            Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 64, output: 64),
            Endpoint("Col02", HecateEndpointSelector.VendorUsagePage, input: 17, output: 17)
        };

        var binding = HecateEndpointSelector.Select(endpoints, model);

        Assert.NotNull(binding);
        Assert.Equal(HecateProtocolFamily.JlReport64, binding.Protocol);
        Assert.Single(binding.Endpoints);
    }

    [Fact]
    public void ResolveProtocol_RequiresAVendorCollectionWithAReadableReply()
    {
        Assert.Equal(
            HecateProtocolFamily.Unknown,
            HecateEndpointSelector.ResolveProtocol(
                Endpoint("Col03", 0x000C, input: 64, output: 64)));
        Assert.Equal(
            HecateProtocolFamily.Unknown,
            HecateEndpointSelector.ResolveProtocol(
                Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 0, output: 64)));
        Assert.Equal(
            HecateProtocolFamily.Unknown,
            HecateEndpointSelector.ResolveProtocol(
                Endpoint("Col03", HecateEndpointSelector.VendorUsagePage, input: 64, output: 40)));
    }

    private static HecateHidEndpoint Endpoint(
        string collection,
        ushort usagePage,
        int input,
        int output) =>
        new(
            $@"\?hid#vid_35bb&pid_a226&mi_03&{collection}#8&2f9a1f90&0&0000",
            0x35BB,
            0xA226,
            usagePage,
            input,
            output,
            "HECATE G3 MAX无线版");
}
