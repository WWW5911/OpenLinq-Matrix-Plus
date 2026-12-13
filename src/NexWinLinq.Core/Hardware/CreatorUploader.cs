using System.Collections.Concurrent;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Hardware;

/// <summary>
/// Uploads one device framebuffer to the Matrix900 using the official,
/// device-flow-controlled sequence (LibPhanteks.LedMaster900.SetMatrix):
///
///   1. init report  01 05 FF 00 00 01 01   (one matrix region)
///   2. wait briefly for the device to prepare
///   3. send chunk 0; whenever the device acknowledges chunk p (an input report
///      with command 0x05 whose page index = p), send chunk p+1, until the last
///      of the 49 chunks is acknowledged.
///
/// No activation report is sent — the device commits the image as the chunks
/// arrive. Reports are written fire-and-forget; acks arrive via the connection's
/// asynchronous input receiver, so a write is never blocked on a read.
/// </summary>
public static class CreatorUploader
{
    public static void Upload(
        IReportConnection connection,
        ReadOnlySpan<byte> frame,
        int initDelayMs = 100,
        int ackTimeoutMs = 2000,
        Func<bool>? cancelled = null)
    {
        var chunks = CreatorProtocol.BuildFrameReports(frame); // 49 chunks, pages in bytes 3-4
        int chunkCount = chunks.Length;

        using var acks = new BlockingCollection<int>();
        void Handler(byte[] buf)
        {
            // Device chunk acknowledgement: command 0x05, not the init echo (byte 2 == 0xFF).
            if (buf.Length >= 5 && buf[0] == Matrix900.ReportId && buf[1] == 0x05 && buf[2] != 0xFF)
                acks.Add(buf[4] | (buf[3] << 8));
        }

        connection.InputReceived += Handler;
        try
        {
            connection.Write(CreatorProtocol.BuildInitReport());
            if (initDelayMs > 0) Thread.Sleep(initDelayMs);

            connection.Write(chunks[0]);
            while (true)
            {
                if (cancelled?.Invoke() == true)
                    throw new IOException("Matrix900 upload cancelled.");
                if (!acks.TryTake(out int page, ackTimeoutMs))
                    throw new IOException("Matrix900 upload acknowledgement timed out.");
                if (page + 1 >= chunkCount)
                    break; // last chunk acknowledged
                connection.Write(chunks[page + 1]);
            }

            // Commit the uploaded framebuffer. The official SetMatrix omits a
            // standalone activation but always follows with a 0x03 widget-config
            // (SetLedInfo) which commits; for a pure framebuffer we send the
            // verified one-slot activation report (01 03 ...), which is what made
            // the early single-frame uploads appear on the panel.
            connection.Write(CreatorProtocol.BuildActivationReport());
        }
        finally
        {
            connection.InputReceived -= Handler;
        }
    }
}
