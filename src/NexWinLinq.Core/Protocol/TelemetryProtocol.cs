namespace NexWinLinq.Core.Protocol;

/// <summary>
/// Verified live-telemetry report (command 0x01).
/// Port of build_telemetry_report in src/nextuxlinq/protocol.py.
/// </summary>
public static class TelemetryProtocol
{
    private const byte CommandTelemetry = 0x01;
    private const byte TelemetryPayloadLength = 0x14;

    /// <summary>
    /// Build a verified telemetry report.
    /// cpu/gpu temperature: 0..255 C; fanRpm: 0..65535; timestamp: unix seconds (0..uint.MaxValue).
    /// </summary>
    public static byte[] BuildTelemetryReport(int cpuTemperature, int gpuTemperature, int fanRpm, long timestamp)
    {
        if (cpuTemperature < 0 || cpuTemperature > 0xFF)
            throw new ArgumentOutOfRangeException(nameof(cpuTemperature));
        if (gpuTemperature < 0 || gpuTemperature > 0xFF)
            throw new ArgumentOutOfRangeException(nameof(gpuTemperature));
        if (fanRpm < 0 || fanRpm > 0xFFFF)
            throw new ArgumentOutOfRangeException(nameof(fanRpm));
        if (timestamp < 0 || timestamp > 0xFFFFFFFFL)
            throw new ArgumentOutOfRangeException(nameof(timestamp));

        var report = new byte[Matrix900.HidReportSize];
        report[0] = Matrix900.ReportId;
        report[1] = CommandTelemetry;
        report[5] = TelemetryPayloadLength;
        report[6] = (byte)cpuTemperature;
        report[7] = (byte)gpuTemperature;
        report[9] = (byte)((fanRpm >> 8) & 0xFF);
        report[10] = (byte)(fanRpm & 0xFF);
        report[21] = (byte)((timestamp >> 24) & 0xFF);
        report[22] = (byte)((timestamp >> 16) & 0xFF);
        report[23] = (byte)((timestamp >> 8) & 0xFF);
        report[24] = (byte)(timestamp & 0xFF);
        report[25] = 0x07;
        return report;
    }
}
