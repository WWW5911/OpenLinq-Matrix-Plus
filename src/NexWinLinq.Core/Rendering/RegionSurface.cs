using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering;

/// <summary>
/// An isolated local RGB888 drawing surface with deterministic clipping and a
/// parallel "foreground mask" marking pixels eligible for display effects.
/// Port of RegionSurface in src/nextuxlinq/rendering_v2/surface.py.
/// </summary>
public sealed class RegionSurface
{
    private readonly byte[] _data;
    private readonly byte[] _mask; // 0/1 per pixel

    public int Width { get; }
    public int Height { get; }

    public RegionSurface(int width, int height, Rgb? initialColor = null)
    {
        if (width < 1 || width > Matrix900.MatrixWidth)
            throw new ArgumentException($"surface width must be between 1 and {Matrix900.MatrixWidth}.");
        if (height < 1 || height > Matrix900.MatrixHeight)
            throw new ArgumentException($"surface height must be between 1 and {Matrix900.MatrixHeight}.");
        Width = width;
        Height = height;
        _data = new byte[width * height * Matrix900.RgbChannels];
        _mask = new byte[width * height];
        Fill(initialColor ?? Rgb.Black);
    }

    public int PixelCount => Width * Height;

    public void Fill(Rgb color, bool effectEligible = false)
    {
        for (int i = 0; i < PixelCount; i++)
        {
            int o = i * Matrix900.RgbChannels;
            _data[o] = color.R;
            _data[o + 1] = color.G;
            _data[o + 2] = color.B;
            _mask[i] = (byte)(effectEligible ? 1 : 0);
        }
    }

    /// <summary>Write one semantic foreground pixel; returns false if clipped.</summary>
    public bool SetPixel(int x, int y, Rgb color, bool effectEligible = true)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return false;
        int px = y * Width + x;
        int o = px * Matrix900.RgbChannels;
        _data[o] = color.R;
        _data[o + 1] = color.G;
        _data[o + 2] = color.B;
        _mask[px] = (byte)(effectEligible ? 1 : 0);
        return true;
    }

    /// <summary>Fill the clipped intersection of a local rectangle; returns pixels written.</summary>
    public int FillRect(int x, int y, int width, int height, Rgb color, bool effectEligible = false)
    {
        if (width < 0 || height < 0)
            throw new ArgumentException("rectangle width and height must not be negative.");
        if (width == 0 || height == 0) return 0;

        int startX = Math.Max(0, x);
        int startY = Math.Max(0, y);
        int endX = Math.Min(Width, x + width);
        int endY = Math.Min(Height, y + height);
        if (startX >= endX || startY >= endY) return 0;

        for (int ry = startY; ry < endY; ry++)
            for (int rx = startX; rx < endX; rx++)
            {
                int px = ry * Width + rx;
                int o = px * Matrix900.RgbChannels;
                _data[o] = color.R;
                _data[o + 1] = color.G;
                _data[o + 2] = color.B;
                _mask[px] = (byte)(effectEligible ? 1 : 0);
            }
        return (endX - startX) * (endY - startY);
    }

    public byte[] ToBytes() => (byte[])_data.Clone();
    public byte[] ForegroundMask() => (byte[])_mask.Clone();

    /// <summary>Copy one exact in-bounds RGB row segment (compositor use).</summary>
    internal void WriteRgbRow(int x, int y, ReadOnlySpan<byte> payload)
    {
        int pixelWidth = payload.Length / Matrix900.RgbChannels;
        if (x < 0 || y < 0 || y >= Height || x + pixelWidth > Width)
            throw new ArgumentException("row payload must fit inside the surface.");
        int o = (y * Width + x) * Matrix900.RgbChannels;
        payload.CopyTo(_data.AsSpan(o, payload.Length));
    }

    internal void WriteMaskRow(int x, int y, ReadOnlySpan<byte> payload)
    {
        if (x < 0 || y < 0 || y >= Height || x + payload.Length > Width)
            throw new ArgumentException("mask row payload must fit inside the surface.");
        int o = y * Width + x;
        payload.CopyTo(_mask.AsSpan(o, payload.Length));
    }
}
