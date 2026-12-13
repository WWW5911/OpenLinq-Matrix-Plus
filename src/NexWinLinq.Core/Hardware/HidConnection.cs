using HidSharp;
using HidSharp.Reports.Input;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Hardware;

/// <summary>
/// Windows HID transport for the Matrix900 using HidSharp — the library the
/// official Phanteks NexLinq app ships. Replicates the official transport model
/// (LibPhanteks.LedMaster900): fire-and-forget writes plus a HidSharp
/// <see cref="HidDeviceInputReceiver"/> that surfaces the device's input reports
/// (per-chunk acknowledgements) through <see cref="InputReceived"/>. Using the
/// receiver — rather than a manual stream.Read on another thread — is required:
/// concurrent manual Read/Write on one HidStream starves the ack path and the
/// upload stalls after the first frame.
/// </summary>
public sealed class HidConnection : IReportConnection
{
    private readonly HidStream _stream;
    private readonly HidDeviceInputReceiver? _receiver;
    private readonly int _inputLength;

    public event Action<byte[]>? InputReceived;

    public HidConnection(HidDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var config = new OpenConfiguration();
        config.SetOption(OpenOption.Exclusive, false);
        _stream = device.Open(config);
        _inputLength = device.GetMaxInputReportLength();
        if (_inputLength <= 0) _inputLength = Matrix900.HidReportSize;

        try
        {
            var descriptor = device.GetReportDescriptor();
            _receiver = descriptor.CreateHidDeviceInputReceiver();
            _receiver.Received += OnReceived;
            _receiver.Start(_stream);
        }
        catch
        {
            _receiver = null; // some stacks cannot build a receiver; uploads will time out and reconnect
        }
    }

    private void OnReceived(object? sender, EventArgs e)
    {
        if (_receiver is null) return;
        var buffer = new byte[_inputLength];
        while (_receiver.TryRead(buffer, 0, out _))
        {
            var copy = new byte[buffer.Length];
            Array.Copy(buffer, copy, buffer.Length);
            try { InputReceived?.Invoke(copy); } catch { /* observers must not break the receiver */ }
        }
    }

    public void Write(byte[] report)
    {
        if (report.Length != Matrix900.HidReportSize)
            throw new ArgumentException($"HID report must be exactly {Matrix900.HidReportSize} bytes.", nameof(report));
        _stream.Write(report);
    }

    public void Close()
    {
        if (_receiver is not null) _receiver.Received -= OnReceived;
        try { _stream.Dispose(); } catch { /* ignore */ }
    }

    public void Dispose() => Close();
}
