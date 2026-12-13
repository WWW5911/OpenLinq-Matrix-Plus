namespace NexWinLinq.Core.Protocol;

/// <summary>
/// Verified Creator framebuffer upload protocol for the Matrix900.
/// Byte-exact port of build_creator_* in src/nextuxlinq/creator.py.
///
/// One complete display update is exactly 51 HID reports of 64 bytes each:
/// 1 initialization report, 49 framebuffer data chunks, 1 activation report.
/// </summary>
public static class CreatorProtocol
{
    /// <summary>Initialization report (command 0x05), sent once before the data chunks.</summary>
    public static byte[] BuildInitReport()
    {
        var report = new byte[Matrix900.HidReportSize];
        // 01 05 ff 00 00 01 01
        report[0] = 0x01;
        report[1] = 0x05;
        report[2] = 0xFF;
        report[5] = 0x01;
        report[6] = 0x01;
        return report;
    }

    /// <summary>
    /// 49 framebuffer data chunks (command 0x05), each carrying up to 56 payload bytes.
    /// </summary>
    public static byte[][] BuildFrameReports(ReadOnlySpan<byte> frame)
    {
        if (frame.Length != Matrix900.FrameSize)
            throw new ArgumentException(
                $"Matrix900 Creator frame must contain exactly {Matrix900.FrameSize} bytes.", nameof(frame));

        int chunkCount = (Matrix900.FrameSize + Matrix900.CreatorDataBytesPerReport - 1)
                         / Matrix900.CreatorDataBytesPerReport; // 49
        var reports = new byte[chunkCount][];

        for (int index = 0; index < chunkCount; index++)
        {
            int start = index * Matrix900.CreatorDataBytesPerReport;
            int len = Math.Min(Matrix900.CreatorDataBytesPerReport, Matrix900.FrameSize - start);

            var report = new byte[Matrix900.HidReportSize];
            report[0] = 0x01;
            report[1] = 0x05;
            // bytes 2..4: zero-based chunk index, big-endian (3 bytes)
            report[2] = (byte)((index >> 16) & 0xFF);
            report[3] = (byte)((index >> 8) & 0xFF);
            report[4] = (byte)(index & 0xFF);
            report[5] = (byte)(2 + len);               // payload length + 2
            report[6] = Matrix900.MatrixWidth;         // 0x5a
            report[7] = Matrix900.MatrixHeight;        // 0x0a
            frame.Slice(start, len).CopyTo(report.AsSpan(8, len));
            reports[index] = report;
        }

        return reports;
    }

    /// <summary>Activation report (command 0x03), sent last; commits the uploaded frame.</summary>
    public static byte[] BuildActivationReport()
    {
        var report = new byte[Matrix900.HidReportSize];
        // 01 03 01 00 00 22 01 04 01 01 02 ff ff ff 00 00 00 ff 00 64 00
        byte[] prefix =
        {
            0x01, 0x03, 0x01, 0x00, 0x00, 0x22, 0x01, 0x04, 0x01, 0x01, 0x02,
            0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x64, 0x00
        };
        Array.Copy(prefix, report, prefix.Length);
        return report;
    }

    /// <summary>
    /// Build the complete 51-report Creator upload transaction for a device framebuffer.
    /// </summary>
    public static byte[][] BuildUploadReports(ReadOnlySpan<byte> frame)
    {
        var frameReports = BuildFrameReports(frame);
        var reports = new byte[frameReports.Length + 2][];
        reports[0] = BuildInitReport();
        Array.Copy(frameReports, 0, reports, 1, frameReports.Length);
        reports[^1] = BuildActivationReport();
        return reports;
    }
}
