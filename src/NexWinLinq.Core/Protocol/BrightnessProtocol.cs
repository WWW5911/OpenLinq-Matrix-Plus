namespace NexWinLinq.Core.Protocol;

/// <summary>
/// Verified brightness (display-settings, command 0x04) protocol.
/// Port of encode_brightness / build_brightness_report in src/nextuxlinq/protocol.py.
/// </summary>
public static class BrightnessProtocol
{
    public const int MinBrightnessPercent = 10;
    public const int MaxBrightnessPercent = 100;
    public const int BrightnessStepPercent = 10;

    private const byte CommandDisplaySettings = 0x04;

    /// <summary>
    /// Encode a NexLinq brightness percentage (10..100 in 10% steps) as a device value.
    /// Matches round(60 + (percentage - 1) * 120 / 99) from the Windows captures.
    /// </summary>
    public static byte EncodeBrightness(int percentage)
    {
        if (percentage < MinBrightnessPercent || percentage > MaxBrightnessPercent)
            throw new ArgumentOutOfRangeException(nameof(percentage),
                "Brightness percentage must be between 10 and 100.");
        if (percentage % BrightnessStepPercent != 0)
            throw new ArgumentException("Brightness percentage must use ten-percent steps.", nameof(percentage));

        int numerator = (60 * 99) + ((percentage - 1) * 120);
        return (byte)((numerator + 49) / 99);
    }

    /// <summary>Build the verified 64-byte display-settings report.</summary>
    public static byte[] BuildBrightnessReport(int percentage)
    {
        var report = new byte[Matrix900.HidReportSize];
        report[0] = Matrix900.ReportId;
        report[1] = CommandDisplaySettings;
        report[5] = 0x01;
        report[6] = EncodeBrightness(percentage);
        return report;
    }
}
