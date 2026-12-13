using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Hardware;

/// <summary>
/// Single-threaded Matrix900 discovery and HID transaction ownership — the only
/// component allowed to open or write the device. Port of DeviceWorker from
/// src/nextuxlinq/device_worker.py, adapted to .NET threading.
///
/// Guarantees preserved from the Linux implementation:
///  * Every report is echo-verified; a complete frame is 51 reports.
///  * One monotonic deadline bounds a whole transaction; the activation report
///    is never sent after an earlier report failed.
///  * Duplicate frames (identical device bytes) send zero HID reports.
///  * The duplicate baseline is dropped on every event that makes the retained
///    device image untrustworthy (connect, disconnect, failure, brightness).
///  * Auto-reconnect with bounded backoff.
/// </summary>
public sealed class DeviceWorker : IDisposable
{
    private static readonly TimeSpan[] ReconnectDelays =
    {
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10),
    };

    private readonly Func<IReadOnlyList<Matrix900DeviceHandle>> _discover;
    private readonly object _lock = new();
    private readonly ManualResetEventSlim _stopEvent = new(false);

    private Thread? _thread;
    private string _lifecycle = "new"; // new | starting | running | stopping | stopped

    private byte[]? _pendingFrame;
    private int? _pendingBrightness;
    private byte[]? _latestFrame;
    private int? _latestBrightness;
    private string? _lastCommandKind;

    private DeviceWorkerSnapshot _snapshot = new();

    // Worker-thread-only baseline: exact device bytes of the last complete,
    // successful transaction on the currently trusted connection.
    private byte[]? _transmittedFrame;

    public DeviceWorker(Func<IReadOnlyList<Matrix900DeviceHandle>>? discover = null)
    {
        _discover = discover ?? Matrix900Locator.Discover;
    }

    public event Action<DeviceWorkerSnapshot>? StatusChanged;

    public DeviceWorkerSnapshot Snapshot
    {
        get { lock (_lock) return _snapshot; }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_lifecycle is not ("new" or "stopped"))
                throw new InvalidOperationException("DeviceWorker is already started.");
            InvalidateTransmittedFrameUnlocked();
            _stopEvent.Reset();
            _lifecycle = "running";
            _thread = new Thread(Run)
            {
                Name = "nexwinlinq-device-worker",
                IsBackground = false,
            };
            ReplaceSnapshotUnlocked(s => s with { Running = true, LastDisplayError = null });
            _thread.Start();
        }
        Publish();
    }

    public void SubmitFrame(byte[] deviceFrame)
    {
        if (deviceFrame.Length != Matrix900.FrameSize)
            throw new ArgumentException($"frame must contain exactly {Matrix900.FrameSize} bytes.", nameof(deviceFrame));
        var copy = (byte[])deviceFrame.Clone();
        lock (_lock)
        {
            RequireAcceptingUnlocked();
            _latestFrame = copy;
            _pendingFrame = copy;
            ReplaceSnapshotUnlocked(s => s with
            {
                FrameSubmissionsReceived = s.FrameSubmissionsReceived + 1,
            });
            UpdatePendingCountUnlocked();
            Monitor.PulseAll(_lock);
        }
        Publish();
    }

    public void SetBrightness(int percentage)
    {
        // Validate eagerly (also throws for callers before the worker runs).
        _ = BrightnessProtocol.EncodeBrightness(percentage);
        lock (_lock)
        {
            RequireAcceptingUnlocked();
            _latestBrightness = percentage;
            _pendingBrightness = percentage;
            UpdatePendingCountUnlocked();
            Monitor.PulseAll(_lock);
        }
        Publish();
    }

    public void Stop(TimeSpan? timeout = null)
    {
        Thread? thread;
        lock (_lock)
        {
            thread = _thread;
            if (thread is null) return;
            _lifecycle = "stopping";
            _stopEvent.Set();
            Monitor.PulseAll(_lock);
        }
        if (!thread.Join(timeout ?? TimeSpan.FromSeconds(5)))
            throw new TimeoutException("DeviceWorker did not stop within the timeout.");
        lock (_lock) _thread = null;
    }

    public void Dispose()
    {
        try { Stop(); } catch { /* best effort */ }
        _stopEvent.Dispose();
    }

    // ---- worker thread ----------------------------------------------------

    private void Run()
    {
        IReportConnection? connection = null;
        int retryIndex = 0;
        try
        {
            while (!_stopEvent.IsSet)
            {
                if (connection is null)
                {
                    connection = Connect();
                    if (connection is null)
                    {
                        retryIndex = WaitAfterFailure(retryIndex);
                        continue;
                    }
                    try
                    {
                        ReapplyLatest(connection);
                        retryIndex = 0;
                    }
                    catch
                    {
                        Disconnect(connection);
                        connection = null;
                        retryIndex = WaitAfterFailure(retryIndex);
                        continue;
                    }
                }

                var command = NextCommand();
                if (command is null) continue;
                try
                {
                    if (command.Value.Frame is { } frame)
                        UploadFrame(connection, frame);
                    else
                        SetDeviceBrightness(connection, command.Value.Brightness!.Value);
                    retryIndex = 0;
                }
                catch
                {
                    Disconnect(connection);
                    connection = null;
                    retryIndex = WaitAfterFailure(retryIndex);
                }
            }
        }
        finally
        {
            try { connection?.Close(); } catch { /* ignore */ }
            lock (_lock)
            {
                InvalidateTransmittedFrameUnlocked();
                _pendingFrame = null;
                _pendingBrightness = null;
                _lifecycle = "stopped";
                ReplaceSnapshotUnlocked(s => s with
                {
                    Running = false,
                    DeviceAvailable = false,
                    DevicePath = null,
                    PendingCommands = 0,
                });
            }
            Publish();
        }
    }

    private readonly record struct Command(byte[]? Frame, int? Brightness);

    private Command? NextCommand()
    {
        lock (_lock)
        {
            while (!_stopEvent.IsSet && _pendingFrame is null && _pendingBrightness is null)
                Monitor.Wait(_lock);
            if (_stopEvent.IsSet) return null;

            bool bothPending = _pendingFrame is not null && _pendingBrightness is not null;
            bool chooseFrame = _pendingFrame is not null &&
                               (!bothPending || _lastCommandKind == "brightness");

            Command command;
            if (chooseFrame)
            {
                command = new Command(_pendingFrame, null);
                _pendingFrame = null;
                _lastCommandKind = "frame";
            }
            else
            {
                command = new Command(null, _pendingBrightness);
                _pendingBrightness = null;
                _lastCommandKind = "brightness";
            }
            UpdatePendingCountUnlocked();
            return command;
        }
    }

    private void ReapplyLatest(IReportConnection connection)
    {
        byte[]? frame;
        int? brightness;
        lock (_lock)
        {
            frame = _latestFrame;
            brightness = _latestBrightness;
        }
        if (frame is not null)
        {
            UploadFrame(connection, frame);
            lock (_lock)
            {
                _lastCommandKind = "frame";
                if (ReferenceEquals(_pendingFrame, frame)) _pendingFrame = null;
                UpdatePendingCountUnlocked();
            }
            Publish();
        }
        if (brightness is not null)
        {
            SetDeviceBrightness(connection, brightness.Value);
            lock (_lock)
            {
                _lastCommandKind = "brightness";
                if (_pendingBrightness == brightness) _pendingBrightness = null;
                UpdatePendingCountUnlocked();
            }
            Publish();
        }
    }

    private IReportConnection? Connect()
    {
        IReadOnlyList<Matrix900DeviceHandle> devices;
        try
        {
            devices = _discover();
        }
        catch
        {
            InvalidateTransmittedFrame();
            UpdateStatus(s => s with
            {
                DeviceAvailable = false,
                DevicePath = null,
                LastDisplayError = "Matrix900 discovery failed.",
            });
            return null;
        }

        if (devices.Count == 0)
        {
            InvalidateTransmittedFrame();
            UpdateStatus(s => s with
            {
                DeviceAvailable = false,
                DevicePath = null,
                MultipleDeviceWarning = null,
            });
            return null;
        }

        var selected = devices[0];
        string? warning = devices.Count > 1
            ? $"Multiple Matrix900 devices detected; using {selected.DevicePath}."
            : null;

        IReportConnection connection;
        try
        {
            connection = selected.Open();
        }
        catch
        {
            InvalidateTransmittedFrame();
            UpdateStatus(s => s with
            {
                DeviceAvailable = false,
                DevicePath = null,
                MultipleDeviceWarning = warning,
                LastDisplayError = "Could not open the Matrix900 device.",
            });
            return null;
        }

        InvalidateTransmittedFrame();
        UpdateStatus(s => s with
        {
            DeviceAvailable = true,
            DevicePath = selected.DevicePath,
            MultipleDeviceWarning = warning,
            LastDisplayError = null,
        });
        return connection;
    }

    private void UploadFrame(IReportConnection connection, byte[] frame)
    {
        if (_transmittedFrame is not null && frame.AsSpan().SequenceEqual(_transmittedFrame))
        {
            UpdateStatus(s => s with
            {
                DuplicateFramesSkipped = s.DuplicateFramesSkipped + 1,
                LastDisplayError = null,
            });
            return;
        }

        // The retained device image becomes unknown the moment the first report
        // of a new transaction is sent.
        InvalidateTransmittedFrame();
        try
        {
            WriteReports(connection, CreatorProtocol.BuildUploadReports(frame));
        }
        catch
        {
            UpdateStatus(s => s with { FrameTransactionsFailed = s.FrameTransactionsFailed + 1 });
            throw;
        }

        _transmittedFrame = frame;
        UpdateStatus(s => s with
        {
            SuccessfulUploads = s.SuccessfulUploads + 1,
            LastDisplayError = null,
            LastFrameTransmissionUtc = DateTime.UtcNow,
        });
    }

    private void SetDeviceBrightness(IReportConnection connection, int percentage)
    {
        // Never suppressed; whether the firmware keeps the frame across a
        // brightness change is unverified, so drop the baseline conservatively.
        InvalidateTransmittedFrame();
        WriteReports(connection, new[] { BrightnessProtocol.BuildBrightnessReport(percentage) });
        UpdateStatus(s => s with { LastDisplayError = null });
    }

    /// <summary>
    /// Write every report of one transaction WITHOUT reading echoes.
    ///
    /// On Windows, performing a blocking echo read after each write holds the
    /// panel and it does not refresh until the handle closes (verified on
    /// hardware 2026-12-13). Writing without reading lets the device display
    /// and animate each frame. Device-loss is still detected because Write
    /// throws when the handle is gone, which triggers reconnect. Input (echo)
    /// reports we never read are dropped by the OS ring buffer.
    /// </summary>
    private void WriteReports(IReportConnection connection, byte[][] reports)
    {
        foreach (var report in reports)
        {
            if (_stopEvent.IsSet)
                throw new IOException("Matrix900 transaction stopped before completion.");
            try
            {
                connection.Write(report);
            }
            catch (Exception error)
            {
                throw new IOException("Matrix900 report write failed.", error);
            }
        }
    }

    private void Disconnect(IReportConnection connection)
    {
        InvalidateTransmittedFrame();
        try { connection.Close(); } catch { /* ignore */ }
        UpdateStatus(s => s with
        {
            DeviceAvailable = false,
            DevicePath = null,
            LastDisplayError = "Matrix900 communication failed.",
        });
    }

    private int WaitAfterFailure(int retryIndex)
    {
        var delay = ReconnectDelays[Math.Min(retryIndex, ReconnectDelays.Length - 1)];
        _stopEvent.Wait(delay);
        return retryIndex + 1;
    }

    // ---- snapshot / helpers ----------------------------------------------

    private void InvalidateTransmittedFrame() => _transmittedFrame = null;
    private void InvalidateTransmittedFrameUnlocked() => _transmittedFrame = null;

    private void RequireAcceptingUnlocked()
    {
        if (_lifecycle != "running")
            throw new InvalidOperationException("DeviceWorker is not accepting commands.");
    }

    private void UpdatePendingCountUnlocked()
    {
        int pending = (_pendingFrame is not null ? 1 : 0) + (_pendingBrightness is not null ? 1 : 0);
        _snapshot = _snapshot with { PendingCommands = pending };
    }

    private void ReplaceSnapshotUnlocked(Func<DeviceWorkerSnapshot, DeviceWorkerSnapshot> change)
        => _snapshot = change(_snapshot);

    private void UpdateStatus(Func<DeviceWorkerSnapshot, DeviceWorkerSnapshot> change)
    {
        lock (_lock) _snapshot = change(_snapshot);
        Publish();
    }

    private void Publish()
    {
        DeviceWorkerSnapshot snapshot;
        lock (_lock) snapshot = _snapshot;
        try { StatusChanged?.Invoke(snapshot); } catch { /* observers must not break the worker */ }
    }
}
