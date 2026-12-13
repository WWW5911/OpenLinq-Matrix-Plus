namespace NexWinLinq.Core.Hardware;

/// <summary>
/// One persistent Matrix900 HID connection using the official app's transport
/// model: writes are fire-and-forget, and input reports (the device's per-chunk
/// acknowledgements) arrive asynchronously via <see cref="InputReceived"/>.
/// Never do a blocking read immediately after a write on one thread — on Windows
/// that holds the panel until the handle closes (verified on hardware).
/// </summary>
public interface IReportConnection : IDisposable
{
    /// <summary>Write one 64-byte report without waiting for any response.</summary>
    void Write(byte[] report);

    /// <summary>Raised on a background thread for every input report the device sends.</summary>
    event Action<byte[]> InputReceived;

    void Close();
}
