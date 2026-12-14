using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.App.Imaging;

/// <summary>Turns a Matrix900 device framebuffer (RGB888, 90×10) into an Avalonia bitmap.</summary>
public static class FramePreview
{
    /// <summary>
    /// Build a fresh <see cref="WriteableBitmap"/> from one device frame. A new
    /// bitmap each call guarantees the Image re-uploads its texture (mutating one
    /// in place is cached and never repaints). The small (90×10) bitmaps are left
    /// for the GC — disposing one still in use by the render thread caused flicker.
    /// </summary>
    public static WriteableBitmap ToBitmap(byte[] deviceFrame) => ToBitmap(deviceFrame, 0, Matrix900.MatrixWidth);

    /// <summary>A bitmap of columns <paramref name="firstColumn"/> … +<paramref name="columns"/> of one device frame.</summary>
    public static unsafe WriteableBitmap ToBitmap(byte[] deviceFrame, int firstColumn, int columns)
    {
        int w = columns, h = Matrix900.MatrixHeight;
        var wb = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = wb.Lock())
        {
            byte* basePtr = (byte*)fb.Address;
            int stride = fb.RowBytes;
            for (int y = 0; y < h; y++)
            {
                byte* rowPtr = basePtr + y * stride;
                for (int x = 0; x < w; x++)
                {
                    int src = (y * Matrix900.MatrixWidth + firstColumn + x) * 3;
                    byte* px = rowPtr + x * 4;
                    px[0] = deviceFrame[src + 2]; // B
                    px[1] = deviceFrame[src + 1]; // G
                    px[2] = deviceFrame[src];     // R
                    px[3] = 255;
                }
            }
        }
        return wb;
    }
}
