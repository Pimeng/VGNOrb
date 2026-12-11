using System.Text.Json.Serialization;

namespace VGNOrb.Core.Configuration;

public sealed record AppSettings
{
    /// <summary>Maximum number of devices shown in the HUD at once.</summary>
    public const int MaxHudDevices = 2;

    public bool AlwaysOnTop { get; init; } = true;

    public bool AutoConnectDevice { get; init; } = true;

    public bool PreferHardware { get; init; } = true;

    /// <summary>
    /// Samples the HUD spring at the display refresh rate. Disable it to sample
    /// as fast as the frame clock allows, up to <see cref="MaxSamplingRate"/>.
    /// </summary>
    public bool VerticalSync { get; init; } = true;

    public const int MaxSamplingRate = 1000;

    public int PollIntervalMilliseconds { get; init; } = 5000;

    [JsonConverter(typeof(JsonStringEnumConverter<HudCorner>))]
    public HudCorner HudCorner { get; init; } = HudCorner.TopRight;

    /// <summary>
    /// Ordered device ids the user pinned to the HUD (at most
    /// <see cref="MaxHudDevices"/>). <c>null</c> means the file predates the
    /// setting, so the first discovered devices are used and the selection is
    /// persisted on the next save; an empty array means the user explicitly
    /// deselected every device.
    /// </summary>
    public string[]? HudDeviceIds { get; init; }

    /// <summary>
    /// Clamps hand-edited values so a malformed configuration cannot create a
    /// polling storm or leave the HUD in an undefined corner.
    /// </summary>
    public AppSettings Normalize()
    {
        return this with
        {
            PollIntervalMilliseconds = Math.Clamp(PollIntervalMilliseconds, 1000, 60000),
            HudCorner = Enum.IsDefined(HudCorner) ? HudCorner : HudCorner.TopRight,
            HudDeviceIds = NormalizeHudDeviceIds(HudDeviceIds)
        };
    }

    private static string[]? NormalizeHudDeviceIds(string[]? deviceIds)
    {
        if (deviceIds is null)
        {
            return null;
        }

        var normalized = new List<string>(MaxHudDevices);
        foreach (var deviceId in deviceIds)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                continue;
            }

            var trimmed = deviceId.Trim();
            if (normalized.Contains(trimmed, StringComparer.Ordinal))
            {
                continue;
            }

            normalized.Add(trimmed);
            if (normalized.Count == MaxHudDevices)
            {
                break;
            }
        }

        return [.. normalized];
    }
}
