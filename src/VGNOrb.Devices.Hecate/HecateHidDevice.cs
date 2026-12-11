using System.Collections.ObjectModel;
using System.Globalization;
using HidSharp;
using VGNOrb.Core.Devices;

namespace VGNOrb.Devices.Hecate;

/// <summary>
/// Read-only HID adapter for the battery-capable HECATE family: G3 MAX, G5 MAX,
/// GX03 / GX05, G3M / G5M PRO / ULTRA and their wired, docked and 2.4G receiver
/// variants. Two wire formats are supported and the collection's report size picks
/// the one that is actually used:
/// <list type="bullet">
/// <item>JL 64-byte reports: request <c>D0 35 BB 01 00</c>; reply byte 6 is the
/// percentage, byte 7 the charging flag.</item>
/// <item>Vendor HIDUsb 17-byte reports: request <c>08 04 ... 49</c>; reply byte 6
/// is the percentage, byte 7 the charging flag, bytes 8-9 the voltage.</item>
/// </list>
/// Only the battery/status query is ever written; configuration, lighting,
/// pairing and firmware commands are intentionally not implemented.
/// </summary>
public sealed class HecateHidDevice : IDevice
{
    private const int ReadTimeoutMilliseconds = 500;
    private const int ReadAttemptsReport17 = 2;
    private const int ReadAttemptsReport64 = 1;
    private const int MinimumReadBufferLength = 8;

    private readonly DeviceDescriptor _descriptor;
    private readonly HecateDeviceModel _model;
    private readonly HecateProtocolFamily _protocol;
    private readonly IReadOnlyList<HidDevice> _candidates;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _ioGate = new(1, 1);
    private readonly SemaphoreSlim _batteryGate = new(1, 1);
    private readonly object _sync = new();

    private HidStream? _stream;
    private int _activeCandidate;
    private int _inputReportLength;
    private int _outputReportLength;
    private byte _jlReportId = HecateJlProtocol.ReportIdD0;
    private DeviceConnectionState _connectionState = DeviceConnectionState.Disconnected;
    private HecateBatteryReading? _lastBattery;
    private int _disposed;

    public HecateHidDevice(
        DeviceDescriptor descriptor,
        HecateDeviceModel model,
        HecateProtocolFamily protocol,
        HidDevice primary,
        IReadOnlyList<HidDevice> alternates)
    {
        _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        _model = model ?? throw new ArgumentNullException(nameof(model));
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(alternates);
        if (protocol == HecateProtocolFamily.Unknown)
        {
            throw new ArgumentOutOfRangeException(
                nameof(protocol),
                protocol,
                "HECATE 协议未知，无法创建电量适配器。");
        }

        _protocol = protocol;
        var candidates = new List<HidDevice>(alternates.Count + 1) { primary };
        candidates.AddRange(alternates);
        _candidates = candidates;
        _inputReportLength = FallbackReportLength;
        _outputReportLength = FallbackReportLength;
    }

    public DeviceInfo Info => new(
        _descriptor.Id,
        _descriptor.DisplayName,
        "HECATE",
        StripVendorPrefix(_descriptor.DisplayName),
        "未知",
        _descriptor.Transport);

    public DeviceConnectionState ConnectionState
    {
        get
        {
            lock (_sync)
            {
                return _connectionState;
            }
        }
    }

    public event EventHandler<DeviceConnectionStateChangedEventArgs>? ConnectionStateChanged;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (ConnectionState == DeviceConnectionState.Connected)
            {
                return;
            }

            SetState(DeviceConnectionState.Connecting);
            try
            {
                Exception? lastError = null;
                var opened = false;
                for (var index = 0; index < _candidates.Count && !opened; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    opened = TryOpenCandidate(index, out lastError);
                }

                if (!opened)
                {
                    throw new IOException(
                        "无法打开 HECATE HID 设备；设备可能已被其他程序独占。",
                        lastError);
                }

                SetState(DeviceConnectionState.Connected);
            }
            catch (OperationCanceledException)
            {
                CloseStream();
                SetState(DeviceConnectionState.Disconnected);
                throw;
            }
            catch
            {
                Fault();
                throw;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (ConnectionState == DeviceConnectionState.Disconnected)
            {
                return;
            }

            SetState(DeviceConnectionState.Disconnecting);
            CloseStream();
            SetState(DeviceConnectionState.Disconnected);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task<BatteryStatus> ReadBatteryAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (ConnectionState != DeviceConnectionState.Connected)
        {
            throw new InvalidOperationException("HECATE 设备未连接。");
        }

        await _batteryGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var reading = await QueryBatterySafeAsync(cancellationToken).ConfigureAwait(false);

            lock (_sync)
            {
                _lastBattery = reading;
            }

            return new BatteryStatus(
                reading.Percentage,
                reading.IsCharging,
                DateTimeOffset.UtcNow,
                reading.VoltageMillivolts);
        }
        catch (HecateLinkUnavailableException)
        {
            // The receiver answered, the headset itself is off or unpaired. Keep the
            // HID handle open so the next poll succeeds when the headset returns.
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Any transport failure, including HidSharp reporting the handle closed
            // after an unplug, releases the handle instead of keeping it open.
            Fault();
            throw;
        }
        finally
        {
            _batteryGate.Release();
        }
    }

    public Task<IReadOnlyDictionary<string, string>> ReadParametersAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();

        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["transport"] = _descriptor.Transport,
            ["protocol"] = _protocol == HecateProtocolFamily.JlReport64
                ? "HECATE JL 64 字节"
                : "HECATE HIDUsb 17 字节",
            ["vendor.id"] = $"0x{_model.VendorId:X4}",
            ["product.id"] = $"0x{_model.ProductId:X4}",
            ["model.id"] = _model.Id
        };

        lock (_sync)
        {
            if (_lastBattery is { } battery)
            {
                parameters["battery.charging"] = battery.IsCharging ? "true" : "false";
                if (battery.VoltageMillivolts is { } voltage)
                {
                    parameters["battery.voltage.mv"] = voltage.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        IReadOnlyDictionary<string, string> result =
            new ReadOnlyDictionary<string, string>(parameters);
        return Task.FromResult(result);
    }

    public Task WriteParameterAsync(
        string key,
        string value,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfDisposed();

        throw new NotSupportedException(
            "HECATE 适配器只实现了经过验证的电量读取；参数写入尚未验证。");
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        CloseStream();
        SetState(DeviceConnectionState.Disconnected);
        _lifecycleGate.Dispose();
        _ioGate.Dispose();
        _batteryGate.Dispose();
        return ValueTask.CompletedTask;
    }

    private int FallbackReportLength => _protocol == HecateProtocolFamily.JlReport64
        ? HecateJlProtocol.ReportLength
        : HecateHidUsbProtocol.ReportLength;

    private async Task<HecateBatteryReading> QueryBatterySafeAsync(
        CancellationToken cancellationToken)
    {
        await _ioGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(
                () => QueryBattery(cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ioGate.Release();
        }
    }

    private HecateBatteryReading QueryBattery(CancellationToken cancellationToken)
    {
        if (_protocol == HecateProtocolFamily.JlReport64)
        {
            var outcome = TryQueryCandidates(_jlReportId, cancellationToken);
            if (outcome.Reading is { } reading)
            {
                return reading;
            }

            // A report id that never answered at all may be the other documented
            // variant of the same command (0xE0). Only probe it once per read.
            if (!outcome.SawStatusFrame)
            {
                var alternate = _jlReportId == HecateJlProtocol.ReportIdD0
                    ? HecateJlProtocol.ReportIdE0
                    : HecateJlProtocol.ReportIdD0;
                outcome = TryQueryCandidates(alternate, cancellationToken);
                if (outcome.Reading is { } alternateReading)
                {
                    _jlReportId = alternate;
                    return alternateReading;
                }
            }

            throw new HecateLinkUnavailableException(
                outcome.SawStatusFrame
                    ? "HECATE 接收器已应答，但耳机未与接收器建立连接（请开机或重新配对）。"
                    : "HECATE 接收器没有返回电量数据；请确认耳机已开机并已连接。");
        }

        var report17Outcome = TryQueryCandidates(null, cancellationToken);
        if (report17Outcome.Reading is { } report17Reading)
        {
            return report17Reading;
        }

        throw new HecateLinkUnavailableException("HECATE 设备没有返回有效的电量数据。");
    }

    /// <summary>
    /// Queries every candidate collection once. Collections can be silent when the
    /// vendor table mapped the wrong collection; a status frame with an invalid
    /// payload means the receiver has no headset link and is reported separately so
    /// it is not mistaken for a transport timeout.
    /// </summary>
    private QueryOutcome TryQueryCandidates(
        byte? reportId,
        CancellationToken cancellationToken)
    {
        var sawStatusFrame = false;
        var openedAny = false;
        var sawSuccessfulExchange = false;
        Exception? lastTransportError = null;

        for (var offset = 0; offset < _candidates.Count; offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = (_activeCandidate + offset) % _candidates.Count;
            var stream = EnsureStream(index);
            if (stream is null)
            {
                continue;
            }

            openedAny = true;
            var request = reportId is { } id
                ? HecateJlProtocol.BuildStatusRequest(_outputReportLength, id)
                : HecateHidUsbProtocol.BuildBatteryRequest();

            byte[]? reply;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                stream.Write(request);
                reply = ReadReply(stream, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Only one collection of the composite device carries the command
                // channel; writing to another one fails with ERROR_INVALID_FUNCTION
                // instead of timing out. That is a dead fallback candidate, not a
                // transport fault, so keep trying the remaining candidates.
                lastTransportError = ex;
                continue;
            }

            sawSuccessfulExchange = true;
            if (reply is null)
            {
                continue;
            }

            if (reportId is not null)
            {
                if (HecateJlProtocol.TryParseBattery(reply, out var reading))
                {
                    _activeCandidate = index;
                    return new QueryOutcome(reading, true);
                }

                if (HecateJlProtocol.IsStatusFrame(reply))
                {
                    sawStatusFrame = true;
                }

                continue;
            }

            var reply17 = reply;
            if (reply17.Length >= 2
                && reply17[0] == HecateHidUsbProtocol.ReportId
                && reply17[1] != HecateHidUsbProtocol.BatteryCommand)
            {
                // 0x08 0x0A is the "battery changed" push frame; the actual battery
                // reply follows it.
                try
                {
                    reply17 = ReadReply(stream, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastTransportError = ex;
                    continue;
                }

                if (reply17 is null)
                {
                    continue;
                }
            }

            if (HecateHidUsbProtocol.TryParseBattery(reply17, out var reading17))
            {
                _activeCandidate = index;
                return new QueryOutcome(reading17, true);
            }
        }

        if (!openedAny)
        {
            throw new IOException("无法打开 HECATE HID 设备；设备可能已被移除或被其他程序独占。");
        }

        if (!sawSuccessfulExchange && lastTransportError is not null)
        {
            throw new IOException("HECATE HID 设备读写失败。", lastTransportError);
        }

        return new QueryOutcome(null, sawStatusFrame);
    }

    private HidStream? EnsureStream(int index)
    {
        var current = Volatile.Read(ref _stream);
        if (current is not null && index == _activeCandidate)
        {
            return current;
        }

        CloseStream();
        return TryOpenCandidate(index, out _) ? Volatile.Read(ref _stream) : null;
    }

    private byte[]? ReadReply(HidStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[_inputReportLength];
        var attempts = _protocol == HecateProtocolFamily.JlReport64
            ? ReadAttemptsReport64
            : ReadAttemptsReport17;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read;
            try
            {
                read = stream.Read(buffer, 0, buffer.Length);
            }
            catch (TimeoutException)
            {
                return null;
            }

            if (read <= 0)
            {
                continue;
            }

            var reply = new byte[read];
            Array.Copy(buffer, reply, read);
            return reply;
        }

        return null;
    }

    private bool TryOpenCandidate(int index, out Exception? error)
    {
        error = null;
        var candidate = _candidates[index];
        HidStream stream;
        try
        {
            if (!candidate.TryOpen(out var opened))
            {
                error = new IOException($"无法打开 HECATE HID 接口 {candidate.DevicePath}。");
                return false;
            }

            stream = opened;
        }
        catch (Exception ex)
        {
            error = ex;
            return false;
        }

        stream.ReadTimeout = ReadTimeoutMilliseconds;
        stream.WriteTimeout = ReadTimeoutMilliseconds;
        Volatile.Write(ref _stream, stream);
        _activeCandidate = index;
        _inputReportLength = Math.Max(
            SafeReportLength(candidate.GetMaxInputReportLength, FallbackReportLength),
            MinimumReadBufferLength);
        _outputReportLength = _protocol == HecateProtocolFamily.JlReport64
            ? Math.Max(
                SafeReportLength(candidate.GetMaxOutputReportLength, HecateJlProtocol.ReportLength),
                HecateJlProtocol.ReportLength)
            : HecateHidUsbProtocol.ReportLength;
        return true;
    }

    /// <summary>
    /// Marks the device faulted and releases the HID handle at once. A handle left
    /// open on a device that timed out or was unplugged keeps the old device node
    /// pending removal, which also takes down the other collections of the same USB
    /// device.
    /// </summary>
    private void Fault()
    {
        CloseStream();
        SetState(DeviceConnectionState.Faulted);
    }

    private void CloseStream()
    {
        var stream = Interlocked.Exchange(ref _stream, null);
        stream?.Dispose();
    }

    private void SetState(DeviceConnectionState nextState)
    {
        DeviceConnectionState previousState;
        lock (_sync)
        {
            previousState = _connectionState;
            if (previousState == nextState)
            {
                return;
            }

            _connectionState = nextState;
        }

        ConnectionStateChanged?.Invoke(
            this,
            new DeviceConnectionStateChangedEventArgs(previousState, nextState));
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
    }

    private static string StripVendorPrefix(string name)
    {
        const string prefix = "HECATE ";
        return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? name[prefix.Length..]
            : name;
    }

    private static int SafeReportLength(Func<int> read, int fallback)
    {
        try
        {
            return read();
        }
        catch
        {
            return fallback;
        }
    }

    private readonly record struct QueryOutcome(
        HecateBatteryReading? Reading,
        bool SawStatusFrame);
}
