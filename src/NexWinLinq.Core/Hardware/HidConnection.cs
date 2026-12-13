using HidSharp;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Hardware;

/// <summary>
/// Windows HID transport for the Matrix900 using HidSharp — the same library
/// the official Phanteks NexLinq application ships. Replaces the Linux hidraw
/// transport (src/nextuxlinq/transport.py).
/// </summary>
public sealed class HidConnection : IReportConnection
{
    private readonly HidDevice _device;
    private HidStream? _stream;

    public HidConnection(HidDevice device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        var config = new OpenConfiguration();
        // Shared, non-exclusive access (the official app and this must coexist with the OS HID stack).
        config.SetOption(OpenOption.Exclusive, false);
        _stream = _device.Open(config);
    }

    public byte[]? Transact(byte[] report, TimeSpan timeout)
    {
        var stream = _stream ?? throw new InvalidOperationException("HID connection is closed.");
        if (report.Length != Matrix900.HidReportSize)
            throw new ArgumentException($"HID report must be exactly {Matrix900.HidReportSize} bytes.", nameof(report));

        stream.Write(report);

        int ms = (int)Math.Clamp(timeout.TotalMilliseconds, 1, int.MaxValue);
        stream.ReadTimeout = ms;

        var buffer = new byte[Matrix900.HidReportSize];
        try
        {
            int read = stream.Read(buffer, 0, buffer.Length);
            if (read <= 0)
                return null;
            if (read == buffer.Length)
                return buffer;
            var trimmed = new byte[read];
            Array.Copy(buffer, trimmed, read);
            return trimmed;
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    public void Write(byte[] report)
    {
        var stream = _stream ?? throw new InvalidOperationException("HID connection is closed.");
        if (report.Length != Matrix900.HidReportSize)
            throw new ArgumentException($"HID report must be exactly {Matrix900.HidReportSize} bytes.", nameof(report));
        stream.Write(report);
    }

    public byte[]? Read(TimeSpan timeout)
    {
        var stream = _stream ?? throw new InvalidOperationException("HID connection is closed.");
        stream.ReadTimeout = (int)Math.Clamp(timeout.TotalMilliseconds, 1, int.MaxValue);
        var buffer = new byte[Matrix900.HidReportSize];
        try
        {
            int read = stream.Read(buffer, 0, buffer.Length);
            if (read <= 0) return null;
            if (read == buffer.Length) return buffer;
            var trimmed = new byte[read];
            Array.Copy(buffer, trimmed, read);
            return trimmed;
        }
        catch (TimeoutException) { return null; }
    }

    public void Close()
    {
        var stream = _stream;
        _stream = null;
        stream?.Dispose();
    }

    public void Dispose() => Close();
}
