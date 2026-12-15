using System.IO.Compression;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering;

/// <summary>
/// Draws device frames the way the strip looks, as a PNG: the 60-LED and the 30-LED piece
/// side by side, one row per frame. Off LEDs are small grey marks. Lit LEDs are drawn as
/// light: an LED's value is light output, while a screen value is gamma-encoded, so a lit
/// value is converted (linear → sRGB). That is why a near-black such as #0A0514 shows here
/// as the faint glow it really is on the strip, clearly unlike an LED that is off.
/// </summary>
public static class LedPicture
{
    private const int Pitch = 8, Radius = 3, Margin = 10, SegmentGap = 22, FrameGap = 8;

    public static byte[] Render(IReadOnlyList<byte[]> deviceFrames)
    {
        if (deviceFrames.Count == 0) throw new ArgumentException("no frames to draw.", nameof(deviceFrames));
        int cols = Matrix900.MatrixWidth, rows = Matrix900.MatrixHeight, split = Matrix900.FirstSegmentColumns;
        int width = Margin * 2 + cols * Pitch + SegmentGap;
        int frameHeight = rows * Pitch;
        int height = Margin * 2 + deviceFrames.Count * frameHeight + (deviceFrames.Count - 1) * FrameGap;

        var img = new byte[width * height * 3];
        Fill(img, width, 0, 0, width, height, (10, 10, 13));

        for (int f = 0; f < deviceFrames.Count; f++)
        {
            byte[] frame = deviceFrames[f];
            int top = Margin + f * (frameHeight + FrameGap);
            // the two strip pieces, as dark bars
            Fill(img, width, Margin - 2, top - 2, split * Pitch + 4, frameHeight + 4, (0, 0, 0));
            Fill(img, width, Margin + split * Pitch + SegmentGap - 2, top - 2, (cols - split) * Pitch + 4, frameHeight + 4, (0, 0, 0));
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    int o = (y * cols + x) * 3;
                    byte r = frame[o], g = frame[o + 1], b = frame[o + 2];
                    int cx = Margin + x * Pitch + (x >= split ? SegmentGap : 0) + Pitch / 2;
                    int cy = top + y * Pitch + Pitch / 2;
                    if (r == 0 && g == 0 && b == 0)
                        Disc(img, width, cx, cy, 1, (40, 40, 48));          // off: a faint mark only
                    else
                        Disc(img, width, cx, cy, Radius, (Light(r), Light(g), Light(b)));
                }
        }
        return Png.Encode(img, width, height);
    }

    /// <summary>LED value (linear light) → screen value (sRGB), so dim LEDs look as bright as they do in person.</summary>
    private static byte Light(byte v)
    {
        double l = v / 255.0;
        double s = l <= 0.0031308 ? 12.92 * l : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp((int)Math.Round(s * 255), 0, 255);
    }

    private static void Fill(byte[] img, int width, int x0, int y0, int w, int h, (byte R, byte G, byte B) c)
    {
        int height = img.Length / 3 / width;
        for (int y = Math.Max(0, y0); y < Math.Min(height, y0 + h); y++)
            for (int x = Math.Max(0, x0); x < Math.Min(width, x0 + w); x++)
            {
                int o = (y * width + x) * 3;
                img[o] = c.R; img[o + 1] = c.G; img[o + 2] = c.B;
            }
    }

    private static void Disc(byte[] img, int width, int cx, int cy, int radius, (byte R, byte G, byte B) c)
    {
        double r2 = (radius + 0.5) * (radius + 0.5);
        for (int y = cy - radius; y <= cy + radius; y++)
            for (int x = cx - radius; x <= cx + radius; x++)
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r2)
                {
                    int o = (y * width + x) * 3;
                    img[o] = c.R; img[o + 1] = c.G; img[o + 2] = c.B;
                }
    }
}

/// <summary>A minimal PNG encoder (8-bit RGB, no filtering), enough for previews.</summary>
public static class Png
{
    public static byte[] Encode(byte[] rgb, int width, int height)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                z.WriteByte(0);                                      // filter: none
                z.Write(rgb, y * width * 3, width * 3);
            }
        }

        using var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var header = new byte[13];
        WriteBE(header, 0, width);
        WriteBE(header, 4, height);
        header[8] = 8;                                               // bit depth
        header[9] = 2;                                               // colour type: RGB
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", raw.ToArray());
        Chunk(png, "IEND", Array.Empty<byte>());
        return png.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteBE(len, 0, data.Length);
        s.Write(len);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        uint crc = Crc(typeBytes, 0xFFFFFFFFu);
        crc = Crc(data, crc) ^ 0xFFFFFFFFu;
        var c = new byte[4];
        WriteBE(c, 0, unchecked((int)crc));
        s.Write(c);
    }

    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc(byte[] data, uint crc)
    {
        foreach (byte b in data) crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static void WriteBE(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24); buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8); buffer[offset + 3] = (byte)value;
    }
}
