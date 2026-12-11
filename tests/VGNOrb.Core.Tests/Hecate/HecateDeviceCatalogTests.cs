using VGNOrb.Devices.Hecate;

namespace VGNOrb.Core.Tests.Hecate;

/// <summary>
/// The catalog is a direct transcription of the vendor device table rows that declare
/// <c>support_battery = true</c> (handoff <c>docs/devices.csv</c>). These tests keep the
/// transcription honest when entries are added or edited.
/// </summary>
public sealed class HecateDeviceCatalogTests
{
    [Fact]
    public void All_ContainsExactlyTheBatteryCapableConnectionVariants()
    {
        // 34 battery-capable rows in the vendor table; the two G2 无线 THX rows use
        // product id 0x0000 as a placeholder and cannot be matched, so they are omitted.
        Assert.Equal(32, HecateDeviceCatalog.All.Count);
    }

    [Fact]
    public void All_ContainsOnlyMatchableHecateVariants()
    {
        foreach (var model in HecateDeviceCatalog.All)
        {
            Assert.Equal(HecateDeviceCatalog.VendorId, model.VendorId);
            Assert.NotEqual(0, model.ProductId);
            Assert.False(string.IsNullOrWhiteSpace(model.Id));
            Assert.False(string.IsNullOrWhiteSpace(model.DisplayName));
        }
    }

    [Fact]
    public void All_HasNoDuplicateIdProductPairs()
    {
        var duplicates = HecateDeviceCatalog.All
            .GroupBy(model => (model.Id, model.ProductId))
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void G3MaxWireless_IsMappedToTheValidatedChannel()
    {
        var models = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA226);

        var model = Assert.Single(models);
        Assert.Equal("g3max", model.Id);
        Assert.True(model.Wireless);
        Assert.Equal("mi_03&col03", model.Channel);
        Assert.Equal(HecateProtocolFamily.JlReport64, model.ProtocolHint);
    }

    [Fact]
    public void G3MaxWired_IsMappedToItsOwnCollection()
    {
        var models = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xA225);

        var model = Assert.Single(models);
        Assert.Equal("g3max", model.Id);
        Assert.False(model.Wireless);
        Assert.Equal("mi_03&col02", model.Channel);
    }

    [Fact]
    public void SharedProductId_ReturnsEveryModelThatUsesIt()
    {
        var models = HecateDeviceCatalog.Find(HecateDeviceCatalog.VendorId, 0xD3FB);

        Assert.Equal(2, models.Count);
        Assert.Equal(
            new[] { "g3mpro_upgrades", "g3multra" },
            models.Select(model => model.Id).Order().ToArray());
    }

    [Theory]
    [InlineData("g3mpro_upgrades", HecateProtocolFamily.HidUsbReport17)]
    [InlineData("g2mpro", HecateProtocolFamily.HidUsbReport17)]
    [InlineData("g5multra", HecateProtocolFamily.HidUsbReport17)]
    [InlineData("g3max", HecateProtocolFamily.JlReport64)]
    [InlineData("g5max", HecateProtocolFamily.JlReport64)]
    [InlineData("gx03", HecateProtocolFamily.Unknown)]
    [InlineData("v5maxdock", HecateProtocolFamily.Unknown)]
    public void ProtocolHints_FollowTheVendorProviderMapping(
        string modelId,
        HecateProtocolFamily expected)
    {
        var hints = HecateDeviceCatalog.All
            .Where(model => string.Equals(model.Id, modelId, StringComparison.Ordinal))
            .Select(model => model.ProtocolHint)
            .Distinct()
            .ToArray();

        Assert.Equal(new[] { expected }, hints);
    }

    [Theory]
    [InlineData(0xA226, true)]
    [InlineData(0xA225, true)]
    [InlineData(0xD018, true)]
    [InlineData(0xD3FB, true)]
    [InlineData(0xA236, false)] // HECATE 猎刃S declares support_battery = false
    [InlineData(0x0000, false)] // placeholder product id
    public void IsBatteryCapableProduct_MatchesTheVendorTable(int productId, bool expected)
    {
        Assert.Equal(
            expected,
            HecateDeviceCatalog.IsBatteryCapableProduct(HecateDeviceCatalog.VendorId, productId));
    }

    [Fact]
    public void IsBatteryCapableProduct_RejectsOtherVendors()
    {
        Assert.False(HecateDeviceCatalog.IsBatteryCapableProduct(0x2D99, 0x0028));
        Assert.False(HecateDeviceCatalog.IsBatteryCapableProduct(0x3554, 0xFB51));
    }
}
