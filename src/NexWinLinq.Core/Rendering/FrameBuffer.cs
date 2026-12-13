using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering;

/// <summary>
/// A row-major 90x10 RGB888 frame for the Matrix900.
/// Port of the FrameBuffer dataclass in src/nextuxlinq/creator.py.
/// </summary>
public sealed class FrameBuffer
{
    private readonly byte[] _data = new byte[Matrix900.FrameSize];

    public int Width => Matrix900.MatrixWidth;
    public int Height => Matrix900.MatrixHeight;

    /// <summary>Returns an immutable copy of the RGB888 framebuffer bytes.</summary>
    public byte[] ToBytes()
    {
        var copy = new byte[_data.Length];
        Array.Copy(_data, copy, _data.Length);
        return copy;
    }

    /// <summary>Direct read-only view, for zero-copy preview/upload paths.</summary>
    public ReadOnlySpan<byte> AsSpan() => _data;

    public void Fill(Rgb color)
    {
        for (int i = 0; i < _data.Length; i += Matrix900.RgbChannels)
        {
            _data[i] = color.R;
            _data[i + 1] = color.G;
            _data[i + 2] = color.B;
        }
    }

    public void SetPixel(int x, int y, Rgb color)
    {
        ValidateBounds(x, y);
        int offset = (y * Width + x) * Matrix900.RgbChannels;
        _data[offset] = color.R;
        _data[offset + 1] = color.G;
        _data[offset + 2] = color.B;
    }

    /// <summary>Set a pixel, silently ignoring out-of-bounds coordinates (clipping).</summary>
    public bool TrySetPixel(int x, int y, Rgb color)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return false;
        int offset = (y * Width + x) * Matrix900.RgbChannels;
        _data[offset] = color.R;
        _data[offset + 1] = color.G;
        _data[offset + 2] = color.B;
        return true;
    }

    public void FillRect(int x, int y, int width, int height, Rgb color)
    {
        if (width < 0 || height < 0)
            throw new ArgumentException("Rectangle dimensions must not be negative.");
        if (x < 0 || y < 0 || x + width > Width || y + height > Height)
            throw new ArgumentException("Rectangle is outside the Matrix900 frame.");

        for (int row = y; row < y + height; row++)
            for (int col = x; col < x + width; col++)
            {
                int offset = (row * Width + col) * Matrix900.RgbChannels;
                _data[offset] = color.R;
                _data[offset + 1] = color.G;
                _data[offset + 2] = color.B;
            }
    }

    /// <summary>Copies a region's RGB888 pixels onto the frame at device origin (dx, dy), with clipping.</summary>
    public void BlitRegion(int dx, int dy, int regionWidth, int regionHeight, ReadOnlySpan<byte> regionPixels)
    {
        for (int ry = 0; ry < regionHeight; ry++)
        {
            int ty = dy + ry;
            if (ty < 0 || ty >= Height) continue;
            for (int rx = 0; rx < regionWidth; rx++)
            {
                int tx = dx + rx;
                if (tx < 0 || tx >= Width) continue;
                int src = (ry * regionWidth + rx) * Matrix900.RgbChannels;
                int dst = (ty * Width + tx) * Matrix900.RgbChannels;
                _data[dst] = regionPixels[src];
                _data[dst + 1] = regionPixels[src + 1];
                _data[dst + 2] = regionPixels[src + 2];
            }
        }
    }

    private void ValidateBounds(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            throw new ArgumentException($"Pixel ({x}, {y}) is outside the Matrix900 frame.");
    }
}
