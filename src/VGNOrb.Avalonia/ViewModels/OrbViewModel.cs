using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VGNOrb.Core.Configuration;
using VGNOrb.Core.Devices;

namespace VGNOrb.Avalonia.ViewModels;

/// <summary>
/// Owns the multi-device session: discovery of every supported device, one tile per
/// device, the ordered subset pinned to the HUD (at most two), reconnect/refresh-all
/// commands and the overall tray status.
/// </summary>
public partial class OrbViewModel : ObservableObject, IAsyncDisposable
{
    public const int MaxHudDevices = AppSettings.MaxHudDevices;

    // Plugging in a cable or receiver raises several arrival/removal
    // notifications while Windows enumerates the HID collections, so discovery
    // waits for the burst to settle.
    private static readonly TimeSpan DeviceChangeSettleDelay = TimeSpan.FromMilliseconds(1000);

    private readonly IDeviceDiscoveryService _discovery;
    private readonly IDeviceChangeNotifier? _deviceChanges;
    private readonly Dispatcher _dispatcher;
    private readonly BatteryLevelCacheStore? _batteryLevelCache;
    private readonly int _pollIntervalMilliseconds;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCancellation = new();
    private readonly List<string> _hudSelection;
    private bool _hasPersistedHudSelection;
    private int _disposed;
    private int _deviceChangeGeneration;

    public OrbViewModel(
        IDeviceDiscoveryService discovery,
        int pollIntervalMilliseconds,
        Dispatcher dispatcher,
        BatteryLevelCacheStore? batteryLevelCache = null,
        IDeviceChangeNotifier? deviceChanges = null,
        IReadOnlyList<string>? hudDeviceIds = null)
    {
        _discovery = discovery ?? throw new ArgumentNullException(nameof(discovery));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _batteryLevelCache = batteryLevelCache;
        _pollIntervalMilliseconds = pollIntervalMilliseconds;

        if (hudDeviceIds is null)
        {
            _hudSelection = [];
        }
        else
        {
            _hudSelection = [];
            _hasPersistedHudSelection = true;
            foreach (var deviceId in hudDeviceIds)
            {
                if (string.IsNullOrWhiteSpace(deviceId)
                    || _hudSelection.Contains(deviceId.Trim(), StringComparer.Ordinal)
                    || _hudSelection.Count == MaxHudDevices)
                {
                    continue;
                }

                _hudSelection.Add(deviceId.Trim());
            }
        }

        Devices.CollectionChanged += OnDevicesCollectionChanged;

        _deviceChanges = deviceChanges;
        if (_deviceChanges is not null)
        {
            _deviceChanges.DevicesChanged += OnSystemDevicesChanged;
        }
    }

    /// <summary>Every discovered device; the tray menu lists all of them.</summary>
    public ObservableCollection<DeviceTileViewModel> Devices { get; } = [];

    /// <summary>Devices pinned to the HUD, in selection order (0-2 entries).</summary>
    public ObservableCollection<DeviceTileViewModel> HudDevices { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReconnectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectAllCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _alwaysOnTop = true;

    [ObservableProperty]
    private bool _verticalSync = true;

    [ObservableProperty]
    private HudCorner _hudCorner = HudCorner.TopRight;

    [ObservableProperty]
    private string _statusText = "准备就绪";

    public DeviceTileViewModel? PrimaryDevice => HudDevices.Count > 0 ? HudDevices[0] : null;

    public DeviceTileViewModel? SecondaryDevice => HudDevices.Count > 1 ? HudDevices[1] : null;

    public bool HasHudDevices => HudDevices.Count > 0;

    public bool IsSingleDevice => HudDevices.Count == 1;

    public bool IsDualDevice => HudDevices.Count >= 2;

    public double HudHeight => IsDualDevice ? 200 : 100;

    public int HudDeviceCount => HudDevices.Count;

    public string HudCountText => $"HUD {HudDevices.Count}/{MaxHudDevices}";

    public int ConnectedDeviceCount => Devices.Count(device => device.IsConnected);

    /// <summary>Ordered device ids pinned to the HUD; persisted in the settings file.</summary>
    public IReadOnlyList<string> HudDeviceIds => _hudSelection.ToArray();

    public string TraySummary => Devices.Count == 0
        ? "未连接设备"
        : $"{Devices.Count} 台设备 · {ConnectedDeviceCount} 已连接";

    [RelayCommand(CanExecute = nameof(CanReconnectAll))]
    private async Task ReconnectAllAsync()
    {
        await _lifecycleGate.WaitAsync(_lifetimeCancellation.Token);
        SetBusy(true);

        try
        {
            await DisposeDevicesAsync();
            StatusText = "正在发现设备…";

            var discovered = await _discovery.DiscoverAsync(_lifetimeCancellation.Token);
            var descriptors = discovered
                .Where(descriptor => !string.IsNullOrWhiteSpace(descriptor.Id))
                .DistinctBy(descriptor => descriptor.Id, StringComparer.Ordinal)
                .ToArray();

            if (descriptors.Length == 0)
            {
                StatusText = "未发现可用设备";
                ReconcileHudSelection();
                return;
            }

            foreach (var descriptor in descriptors)
            {
                var tile = new DeviceTileViewModel(
                    descriptor,
                    _pollIntervalMilliseconds,
                    _dispatcher,
                    _batteryLevelCache);
                Devices.Add(tile);
            }

            foreach (var tile in Devices.ToArray())
            {
                await ConnectTileAsync(tile, _lifetimeCancellation.Token);
            }

            ReconcileHudSelection();
            UpdateSummary();
        }
        catch (OperationCanceledException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            StatusText = "操作已取消";
        }
        catch (Exception ex)
        {
            StatusText = $"设备发现失败：{ex.Message}";
        }
        finally
        {
            SetBusy(false);
            _lifecycleGate.Release();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefreshAll))]
    private async Task RefreshAllAsync()
    {
        await _lifecycleGate.WaitAsync(_lifetimeCancellation.Token);
        SetBusy(true);
        try
        {
            var connected = Devices.Where(device => device.IsConnected).ToArray();
            if (connected.Length == 0)
            {
                StatusText = "没有已连接设备";
                return;
            }

            await Task.WhenAll(connected.Select(device => device.RefreshAsync()));
            UpdateSummary();
        }
        catch (OperationCanceledException) when (_lifetimeCancellation.IsCancellationRequested)
        {
            // Application shutdown.
        }
        catch (Exception ex)
        {
            StatusText = $"刷新失败：{ex.Message}";
        }
        finally
        {
            SetBusy(false);
            _lifecycleGate.Release();
        }
    }

    [RelayCommand(CanExecute = nameof(CanDisconnectAll))]
    private async Task DisconnectAllAsync()
    {
        await _lifecycleGate.WaitAsync(_lifetimeCancellation.Token);
        SetBusy(true);
        try
        {
            await DisposeDevicesAsync();
            StatusText = "已断开全部设备";
        }
        catch (Exception ex)
        {
            StatusText = $"断开失败：{ex.Message}";
        }
        finally
        {
            SetBusy(false);
            _lifecycleGate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_deviceChanges is not null)
        {
            _deviceChanges.DevicesChanged -= OnSystemDevicesChanged;
        }

        _lifetimeCancellation.Cancel();
        try
        {
            await _lifecycleGate.WaitAsync();
            try
            {
                await DisposeDevicesAsync();
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }
        finally
        {
            _lifetimeCancellation.Dispose();
            _lifecycleGate.Dispose();
        }
    }

    private void OnSystemDevicesChanged(object? sender, EventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var generation = Interlocked.Increment(ref _deviceChangeGeneration);
        _ = SyncAfterSettleAsync(generation);
    }

    private async Task SyncAfterSettleAsync(int generation)
    {
        await Task.Delay(DeviceChangeSettleDelay).ConfigureAwait(false);

        // A later notification restarted the settle window.
        if (generation != Volatile.Read(ref _deviceChangeGeneration)
            || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        try
        {
            _dispatcher.Post(() => _ = SyncDevicesAsync(), DispatcherPriority.Background);
        }
        catch (InvalidOperationException)
        {
            // Dispatcher is shutting down.
        }
    }

    /// <summary>
    /// Reconciles the rows with the devices currently present after a plug or
    /// unplug: rows whose device disappeared or failed to connect are dropped,
    /// newly present devices fill the free slots, and rows whose device is
    /// unchanged keep their connection and polling untouched.
    /// </summary>
    private async Task SyncDevicesAsync()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        CancellationToken cancellationToken;
        try
        {
            cancellationToken = _lifetimeCancellation.Token;
            await _lifecycleGate.WaitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var discovered = await _discovery.DiscoverAsync(cancellationToken);
            var descriptors = discovered
                .Where(descriptor => !string.IsNullOrWhiteSpace(descriptor.Id))
                .DistinctBy(descriptor => descriptor.Id, StringComparer.Ordinal)
                .ToArray();
            var presentIds = descriptors
                .Select(descriptor => descriptor.Id)
                .ToHashSet(StringComparer.Ordinal);

            var changed = false;
            foreach (var tile in Devices.ToArray())
            {
                if (presentIds.Contains(tile.Id) && tile.IsConnected)
                {
                    continue;
                }

                Devices.Remove(tile);
                await tile.DisposeAsync();
                changed = true;
            }

            var added = new List<DeviceTileViewModel>();
            foreach (var descriptor in descriptors)
            {
                if (Devices.Any(tile => string.Equals(tile.Id, descriptor.Id, StringComparison.Ordinal)))
                {
                    continue;
                }

                var tile = new DeviceTileViewModel(
                    descriptor,
                    _pollIntervalMilliseconds,
                    _dispatcher,
                    _batteryLevelCache);
                Devices.Add(tile);
                added.Add(tile);
            }

            foreach (var tile in added)
            {
                await ConnectTileAsync(tile, cancellationToken);
            }

            if (changed || added.Count > 0)
            {
                ReconcileHudSelection();
                UpdateSummary();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Application shutdown.
        }
        catch (Exception ex)
        {
            StatusText = $"设备同步失败：{ex.Message}";
        }
        finally
        {
            SetBusy(false);
            _lifecycleGate.Release();
        }
    }

    private async Task ConnectTileAsync(
        DeviceTileViewModel tile,
        CancellationToken cancellationToken)
    {
        IDevice? device = null;
        try
        {
            device = await _discovery.ConnectAsync(tile.Descriptor, cancellationToken);
            var attachedDevice = device;
            device = null;

            try
            {
                await tile.AttachAsync(attachedDevice, cancellationToken);
            }
            catch
            {
                await SafeDisposeDeviceAsync(attachedDevice).ConfigureAwait(true);
                throw;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (device is not null)
            {
                await SafeDisposeDeviceAsync(device).ConfigureAwait(true);
            }

            tile.MarkFailed($"连接失败：{ex.Message}");
        }
    }

    private async Task DisposeDevicesAsync()
    {
        var tiles = Devices.ToArray();
        Devices.Clear();

        foreach (var tile in tiles)
        {
            await tile.DisposeAsync();
        }

        ReconcileHudSelection();
        NotifyCollectionStateChanged();
    }

    private void OnDevicesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        NotifyCollectionStateChanged();
    }

    /// <summary>True when the device is currently pinned to the HUD.</summary>
    public bool IsHudSelected(DeviceTileViewModel device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return _hudSelection.Contains(device.Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// Pins or unpins one device in the HUD. The HUD shows at most
    /// <see cref="MaxHudDevices"/> devices: pinning a third device replaces the
    /// secondary slot so the primary selection stays stable.
    /// </summary>
    public void ToggleHudDevice(DeviceTileViewModel device)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (!Devices.Contains(device))
        {
            return;
        }

        _hasPersistedHudSelection = true;
        var index = _hudSelection.FindIndex(id => string.Equals(id, device.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _hudSelection.RemoveAt(index);
        }
        else if (_hudSelection.Count < MaxHudDevices)
        {
            _hudSelection.Add(device.Id);
        }
        else
        {
            _hudSelection[^1] = device.Id;
        }

        RefreshHudDevices();
        OnPropertyChanged(nameof(HudDeviceIds));
    }

    /// <summary>
    /// Rebuilds the HUD subset after discovery. A settings file without a selection
    /// (first run / upgrade) and a selection whose devices all disappeared both fall
    /// back to the first discovered devices so the HUD does not stay blank
    /// unexpectedly.
    /// </summary>
    private void ReconcileHudSelection()
    {
        if (Devices.Count == 0)
        {
            RefreshHudDevices();
            return;
        }

        var presentIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var device in Devices)
        {
            presentIds.Add(device.Id);
        }

        var hasPresentSelection = false;
        foreach (var deviceId in _hudSelection)
        {
            if (presentIds.Contains(deviceId))
            {
                hasPresentSelection = true;
                break;
            }
        }

        if (!_hasPersistedHudSelection || (_hudSelection.Count > 0 && !hasPresentSelection))
        {
            _hasPersistedHudSelection = true;
            _hudSelection.Clear();
            foreach (var device in Devices)
            {
                _hudSelection.Add(device.Id);
                if (_hudSelection.Count == MaxHudDevices)
                {
                    break;
                }
            }

            RefreshHudDevices();
            OnPropertyChanged(nameof(HudDeviceIds));
            return;
        }

        RefreshHudDevices();
    }

    private void RefreshHudDevices()
    {
        var selected = new List<DeviceTileViewModel>(MaxHudDevices);
        foreach (var deviceId in _hudSelection)
        {
            foreach (var device in Devices)
            {
                if (string.Equals(device.Id, deviceId, StringComparison.Ordinal))
                {
                    selected.Add(device);
                    break;
                }
            }
        }

        var unchanged = selected.Count == HudDevices.Count;
        if (unchanged)
        {
            for (var index = 0; index < selected.Count; index++)
            {
                if (!ReferenceEquals(selected[index], HudDevices[index]))
                {
                    unchanged = false;
                    break;
                }
            }
        }

        if (unchanged)
        {
            return;
        }

        HudDevices.Clear();
        foreach (var device in selected)
        {
            HudDevices.Add(device);
        }

        OnPropertyChanged(nameof(PrimaryDevice));
        OnPropertyChanged(nameof(SecondaryDevice));
        OnPropertyChanged(nameof(HasHudDevices));
        OnPropertyChanged(nameof(IsSingleDevice));
        OnPropertyChanged(nameof(IsDualDevice));
        OnPropertyChanged(nameof(HudHeight));
        OnPropertyChanged(nameof(HudDeviceCount));
        OnPropertyChanged(nameof(HudCountText));
    }

    private void NotifyCollectionStateChanged()
    {
        OnPropertyChanged(nameof(PrimaryDevice));
        OnPropertyChanged(nameof(SecondaryDevice));
        OnPropertyChanged(nameof(HasHudDevices));
        OnPropertyChanged(nameof(IsSingleDevice));
        OnPropertyChanged(nameof(IsDualDevice));
        OnPropertyChanged(nameof(HudHeight));
        OnPropertyChanged(nameof(ConnectedDeviceCount));
        OnPropertyChanged(nameof(TraySummary));
        ReconnectAllCommand.NotifyCanExecuteChanged();
        RefreshAllCommand.NotifyCanExecuteChanged();
        DisconnectAllCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSummary()
    {
        var connected = ConnectedDeviceCount;
        if (Devices.Count == 0)
        {
            StatusText = "未发现可用设备";
        }
        else if (connected == 0)
        {
            StatusText = "所有设备均未连接";
        }
        else if (connected == Devices.Count)
        {
            StatusText = $"{connected} 台设备已连接";
        }
        else
        {
            StatusText = $"{connected}/{Devices.Count} 台设备已连接";
        }

        OnPropertyChanged(nameof(ConnectedDeviceCount));
        OnPropertyChanged(nameof(TraySummary));
        RefreshAllCommand.NotifyCanExecuteChanged();
        DisconnectAllCommand.NotifyCanExecuteChanged();
    }

    private bool CanReconnectAll() => !IsBusy;

    private bool CanRefreshAll() =>
        !IsBusy && Devices.Any(device => device.IsConnected);

    private bool CanDisconnectAll() => !IsBusy && Devices.Count > 0;

    private void SetBusy(bool value)
    {
        IsBusy = value;
    }

    private static async Task SafeDisposeDeviceAsync(IDevice device)
    {
        try
        {
            await device.DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Disposal below is the important part.
        }

        try
        {
            await device.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // A failing adapter should not prevent the other tiles from working.
        }
    }
}

