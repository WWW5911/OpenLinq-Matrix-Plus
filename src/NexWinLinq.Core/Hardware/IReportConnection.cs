namespace NexWinLinq.Core.Hardware;

/// <summary>
/// One persistent Matrix900 HID connection. Mirrors the HidrawConnection
/// contract from src/nextuxlinq/transport.py: write one 64-byte report and
/// read back the device's echo.
/// </summary>
public interface IReportConnection : IDisposable
{
    /// <summary>
    /// Write one 64-byte report and read its echo response, waiting up to
    /// <paramref name="timeout"/>. Returns null if no response arrived in time.
    /// </summary>
    byte[]? Transact(byte[] report, TimeSpan timeout);

    /// <summary>Write one 64-byte report without reading its echo.</summary>
    void Write(byte[] report);

    /// <summary>Read one input report (echo), or null on timeout.</summary>
    byte[]? Read(TimeSpan timeout);

    void Close();
}
