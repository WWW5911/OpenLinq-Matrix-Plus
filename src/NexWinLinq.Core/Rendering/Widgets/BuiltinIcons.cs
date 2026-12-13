namespace NexWinLinq.Core.Rendering.Widgets;

/// <summary>A small monochrome icon: a mask where set bits are drawn in the widget color.</summary>
public sealed class IconBitmap
{
    public int Width { get; }
    public int Height { get; }
    private readonly bool[] _pixels;

    private IconBitmap(int width, int height, bool[] pixels)
    {
        Width = width; Height = height; _pixels = pixels;
    }

    public bool At(int x, int y) => _pixels[y * Width + x];

    /// <summary>Build from rows where '#' is on and any other character is off.</summary>
    public static IconBitmap FromRows(string[] rows)
    {
        int h = rows.Length;
        int w = rows[0].Length;
        var px = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            if (rows[y].Length != w) throw new ArgumentException("icon rows must all be the same width.");
            for (int x = 0; x < w; x++) px[y * w + x] = rows[y][x] == '#';
        }
        return new IconBitmap(w, h, px);
    }
}

/// <summary>The built-in 8×8 icon set available to the BuiltInIcon widget.</summary>
public static class BuiltinIcons
{
    public static IconBitmap Get(IconGlyph glyph) => glyph switch
    {
        IconGlyph.Cpu => Cpu,
        IconGlyph.Gpu => Gpu,
        IconGlyph.Thermometer => Thermometer,
        IconGlyph.Fan => Fan,
        IconGlyph.Memory => Memory,
        IconGlyph.Heart => Heart,
        IconGlyph.Blossom => Blossom,
        _ => Blossom,
    };

    private static readonly IconBitmap Cpu = IconBitmap.FromRows(new[]
    {
        " #    # ",
        " ###### ",
        "# #### #",
        "# #### #",
        "# #### #",
        "# #### #",
        " ###### ",
        " #    # ",
    });

    private static readonly IconBitmap Gpu = IconBitmap.FromRows(new[]
    {
        "########",
        "#.####.#",
        "##.##.##",
        "###..###",
        "###..###",
        "##.##.##",
        "#.####.#",
        "########",
    });

    private static readonly IconBitmap Thermometer = IconBitmap.FromRows(new[]
    {
        "...##...",
        "..#..#..",
        "..#..#..",
        "..#..#..",
        "..#..#..",
        ".######.",
        ".######.",
        "..####..",
    });

    private static readonly IconBitmap Fan = IconBitmap.FromRows(new[]
    {
        "..####..",
        ".##..##.",
        "##....##",
        "###..###",
        "###..###",
        "##....##",
        ".##..##.",
        "..####..",
    });

    private static readonly IconBitmap Memory = IconBitmap.FromRows(new[]
    {
        "########",
        "#.#.#.#.",
        "#.#.#.#.",
        "#.#.#.#.",
        "#.#.#.#.",
        "########",
        "##....##",
        "##....##",
    });

    private static readonly IconBitmap Heart = IconBitmap.FromRows(new[]
    {
        ".##..##.",
        "########",
        "########",
        "########",
        ".######.",
        "..####..",
        "...##...",
        "........",
    });

    private static readonly IconBitmap Blossom = IconBitmap.FromRows(new[]
    {
        "...##...",
        "..####..",
        "#.####.#",
        "########",
        "#.####.#",
        "..####..",
        "...##...",
        "........",
    });
}
