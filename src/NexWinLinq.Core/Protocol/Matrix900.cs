namespace NexWinLinq.Core.Protocol;

/// <summary>
/// Verified Phanteks Matrix900 device and framebuffer constants.
/// Transcribed from docs/protocol.md and src/nextuxlinq/creator.py.
/// </summary>
public static class Matrix900
{
    public const int VendorId = 0x2E3C;
    public const int ProductId = 0x6500;

    /// <summary>Vendor-defined HID usage page reported by the device.</summary>
    public const int UsagePage = 0xFF1B;
    public const int Usage = 0x91;
    public const byte ReportId = 0x01;

    public const int MatrixWidth = 90;
    public const int MatrixHeight = 10;
    public const int RgbChannels = 3;

    /// <summary>Complete device framebuffer size in bytes (90 * 10 * 3 = 2700).</summary>
    public const int FrameSize = MatrixWidth * MatrixHeight * RgbChannels;

    /// <summary>Total numbered HID report size including the report id byte.</summary>
    public const int HidReportSize = 64;

    /// <summary>Framebuffer bytes carried by one Creator data chunk.</summary>
    public const int CreatorDataBytesPerReport = 56;
}
