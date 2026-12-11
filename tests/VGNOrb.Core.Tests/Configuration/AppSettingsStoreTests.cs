using VGNOrb.Core.Configuration;

namespace VGNOrb.Core.Tests.Configuration;

public sealed class AppSettingsStoreTests
{
    [Fact]
    public async Task SaveAndLoad_RoundTripsSettingsAsJson()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            var store = new AppSettingsStore(path);
            var settings = new AppSettings
            {
                AlwaysOnTop = false,
                AutoConnectDevice = false,
                PreferHardware = false,
                PollIntervalMilliseconds = 7500,
                VerticalSync = false,
                HudCorner = HudCorner.BottomLeft
            };

            await store.SaveAsync(settings);
            var loaded = await store.LoadAsync();

            Assert.True(File.Exists(path));
            Assert.Equal(settings, loaded);
            var json = await File.ReadAllTextAsync(path);
            Assert.Contains(@"""alwaysOnTop"": false", json);
            Assert.Contains(@"""verticalSync"": false", json);
            Assert.Contains(@"""hudCorner"": ""BottomLeft""", json);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_WithDamagedJson_FallsBackToDefaults()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, "{ this is not json");
            var store = new AppSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.Equal(new AppSettings(), loaded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_WithoutHudCorner_UsesTopRightDefault()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, """{ "alwaysOnTop": false }""");
            var store = new AppSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.Equal(HudCorner.TopRight, loaded.HudCorner);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_WithMissingKeys_KeepsDeclaredDefaults()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, """{ "alwaysOnTop": false }""");
            var store = new AppSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.False(loaded.AlwaysOnTop);
            Assert.True(loaded.AutoConnectDevice);
            Assert.True(loaded.PreferHardware);
            Assert.True(loaded.VerticalSync);
            Assert.Equal(HudCorner.TopRight, loaded.HudCorner);
            Assert.Equal(5000, loaded.PollIntervalMilliseconds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Normalize_ClampsUnsafeManualValues()
    {
        var settings = new AppSettings
        {
            PollIntervalMilliseconds = 5,
            HudCorner = (HudCorner)99
        };

        var normalized = settings.Normalize();

        Assert.Equal(1000, normalized.PollIntervalMilliseconds);
        Assert.Equal(HudCorner.TopRight, normalized.HudCorner);
        Assert.True(normalized.AlwaysOnTop);
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsHudDeviceSelection()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            var store = new AppSettingsStore(path);
            var settings = new AppSettings
            {
                HudDeviceIds = ["vgn-hid:device-a", "hecate:device-b"]
            };

            await store.SaveAsync(settings);
            var loaded = await store.LoadAsync();

            Assert.NotNull(loaded.HudDeviceIds);
            Assert.Equal(["vgn-hid:device-a", "hecate:device-b"], loaded.HudDeviceIds);
            var json = await File.ReadAllTextAsync(path);
            Assert.Contains(@"""hudDeviceIds""", json);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_WithoutHudSelection_LeavesItUnsetForAutoSelection()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, """{ "alwaysOnTop": false }""");
            var store = new AppSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.Null(loaded.HudDeviceIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_WithEmptyHudSelection_KeepsTheExplicitDeselection()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, """{ "hudDeviceIds": [] }""");
            var store = new AppSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.NotNull(loaded.HudDeviceIds);
            Assert.Empty(loaded.HudDeviceIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_WithInvalidHudSelection_FallsBackToAutoSelection()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, """{ "hudDeviceIds": "not-an-array" }""");
            var store = new AppSettingsStore(path);

            var loaded = await store.LoadAsync();

            Assert.Null(loaded.HudDeviceIds);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Normalize_CapsAndDeduplicatesHudSelection()
    {
        var settings = new AppSettings
        {
            HudDeviceIds = [" device-a ", "device-a", "", "device-b", "device-c"]
        };

        var normalized = settings.Normalize();

        Assert.NotNull(normalized.HudDeviceIds);
        Assert.Equal(["device-a", "device-b"], normalized.HudDeviceIds);
    }

    [Fact]
    public void Normalize_PreservesAnExplicitlyEmptyHudSelection()
    {
        var settings = new AppSettings
        {
            HudDeviceIds = []
        };

        var normalized = settings.Normalize();

        Assert.NotNull(normalized.HudDeviceIds);
        Assert.Empty(normalized.HudDeviceIds);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "VGNOrb.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
