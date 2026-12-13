using System.Globalization;

namespace NexWinLinq.Core.Rendering;

/// <summary>One immutable, validated RGB888 pixel.</summary>
public readonly struct Rgb : IEquatable<Rgb>
{
    public byte R { get; }
    public byte G { get; }
    public byte B { get; }

    public Rgb(int r, int g, int b)
    {
        if (r < 0 || r > 255 || g < 0 || g > 255 || b < 0 || b > 255)
            throw new ArgumentOutOfRangeException(nameof(r), "RGB components must be in the range 0..255.");
        R = (byte)r;
        G = (byte)g;
        B = (byte)b;
    }

    public static readonly Rgb Black = new(0, 0, 0);
    public static readonly Rgb White = new(255, 255, 255);

    /// <summary>Parse a canonical "#RRGGBB" color (case-insensitive).</summary>
    public static Rgb FromHex(string value)
    {
        if (string.IsNullOrEmpty(value))
            throw new ArgumentException("Color string must not be empty.", nameof(value));
        var s = value.StartsWith('#') ? value[1..] : value;
        if (s.Length != 6)
            throw new ArgumentException("Color must use #RRGGBB form.", nameof(value));
        return new Rgb(
            int.Parse(s.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(s.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(s.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public bool Equals(Rgb other) => R == other.R && G == other.G && B == other.B;
    public override bool Equals(object? obj) => obj is Rgb other && Equals(other);
    public override int GetHashCode() => (R << 16) | (G << 8) | B;
}
