namespace NexWinLinq.Background;

/// <summary>
/// Draws the 八重櫻 blossom (five pink petals and a gold centre) with plain math, so
/// the background runner can make its tray icon without loading any graphics
/// library. The same pixels are used to write the .ico file the executables carry.
/// </summary>
public static class BlossomIconFactory
{
    private static readonly (byte R, byte G, byte B) Petal = (0xF2, 0xA3, 0xC3);
    private static readonly (byte R, byte G, byte B) Stamen = (0xF7, 0xD7, 0x7A);

    /// <summary>Render the blossom as top-down BGRA pixels with straight (unpremultiplied) alpha.</summary>
    public static byte[] RenderBgra(int size)
    {
        const int ss = 4;                         // 4x4 supersampling for smooth edges
        var pixels = new byte[size * size * 4];
        double c = size / 2.0;
        double petalRx = size * 0.16, petalRy = size * 0.26, petalCy = size * 0.28;
        double stamenR = size * 0.11;

        // Precompute the five petal rotations.
        var cos = new double[5];
        var sin = new double[5];
        for (int i = 0; i < 5; i++)
        {
            double a = -i * 2 * Math.PI / 5;
            cos[i] = Math.Cos(a);
            sin[i] = Math.Sin(a);
        }

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int petalHits = 0, stamenHits = 0;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        double fx = x + (sx + 0.5) / ss - c;
                        double fy = y + (sy + 0.5) / ss - c;
                        if (fx * fx + fy * fy <= stamenR * stamenR) { stamenHits++; continue; }
                        for (int i = 0; i < 5; i++)
                        {
                            // Rotate the sample into petal i's frame, then test the ellipse.
                            double u = fx * cos[i] - fy * sin[i];
                            double v = fx * sin[i] + fy * cos[i] + c;
                            double dx = u / petalRx, dy = (v - petalCy) / petalRy;
                            if (dx * dx + dy * dy <= 1) { petalHits++; break; }
                        }
                    }

                int hits = petalHits + stamenHits;
                if (hits == 0) continue;
                int o = (y * size + x) * 4;
                pixels[o] = (byte)((Petal.B * petalHits + Stamen.B * stamenHits) / hits);
                pixels[o + 1] = (byte)((Petal.G * petalHits + Stamen.G * stamenHits) / hits);
                pixels[o + 2] = (byte)((Petal.R * petalHits + Stamen.R * stamenHits) / hits);
                pixels[o + 3] = (byte)(255 * hits / (ss * ss));
            }
        return pixels;
    }

    /// <summary>
    /// One icon image in the format Windows stores inside .ico files and accepts in
    /// CreateIconFromResourceEx: BITMAPINFOHEADER, bottom-up 32-bit colour, then a
    /// 1-bit AND mask (all zero — the alpha channel carries transparency).
    /// </summary>
    public static byte[] BuildIconImage(int size)
    {
        byte[] bgra = RenderBgra(size);
        int maskStride = (size + 31) / 32 * 4;
        int colorBytes = size * size * 4;
        var image = new byte[40 + colorBytes + maskStride * size];

        var w = new BinaryWriter(new MemoryStream(image));
        w.Write(40);            // biSize
        w.Write(size);          // biWidth
        w.Write(size * 2);      // biHeight (colour + mask)
        w.Write((short)1);      // biPlanes
        w.Write((short)32);     // biBitCount
        w.Write(0);             // biCompression = BI_RGB
        w.Write(colorBytes + maskStride * size);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0);

        for (int row = size - 1; row >= 0; row--)          // DIBs are bottom-up
            w.Write(bgra, row * size * 4, size * 4);
        // The AND mask stays zero-filled.
        return image;
    }

    /// <summary>Create a Windows icon handle for the tray. Free it with DestroyIcon.</summary>
    public static IntPtr CreateHIcon(int size)
    {
        byte[] image = BuildIconImage(size);
        return NativeMethods.CreateIconFromResourceEx(image, (uint)image.Length, true, 0x00030000, size, size, 0);
    }

    /// <summary>Write a multi-resolution .ico file (16–256 px).</summary>
    public static void WriteIcoFile(string path, params int[] sizes)
    {
        if (sizes.Length == 0) sizes = new[] { 16, 20, 24, 32, 48, 64, 256 };
        var images = sizes.Select(BuildIconImage).ToArray();

        using var w = new BinaryWriter(File.Create(path));
        w.Write((short)0);                  // reserved
        w.Write((short)1);                  // type = icon
        w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));   // 0 means 256
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0);               // palette colours
            w.Write((byte)0);               // reserved
            w.Write((short)1);              // planes
            w.Write((short)32);             // bit count
            w.Write(images[i].Length);
            w.Write(offset);
            offset += images[i].Length;
        }
        foreach (var image in images) w.Write(image);
    }
}
