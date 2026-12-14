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

    /// <summary>
    /// The panel is two physical LED strips with a gap between them: device columns
    /// 0…59 are the 60-column strip, 60…89 the 30-column strip. Text that crosses
    /// this boundary is split by the gap, so layouts should keep a block inside one strip.
    /// </summary>
    public const int FirstSegmentColumns = 60;

    /// <summary>
    /// The logical x of a block that should land at device column <paramref name="deviceX"/>.
    /// The compositor mirrors block positions (device_x = width − x − w), so this is its inverse.
    /// </summary>
    public static int LogicalXForDevice(int deviceX, int width) => MatrixWidth - deviceX - width;
    public const int MatrixHeight = 10;
    public const int RgbChannels = 3;

    /// <summary>Complete device framebuffer size in bytes (90 * 10 * 3 = 2700).</summary>
    public const int FrameSize = MatrixWidth * MatrixHeight * RgbChannels;

    /// <summary>Total numbered HID report size including the report id byte.</summary>
    public const int HidReportSize = 64;

    /// <summary>Framebuffer bytes carried by one Creator data chunk.</summary>
    public const int CreatorDataBytesPerReport = 56;
}
