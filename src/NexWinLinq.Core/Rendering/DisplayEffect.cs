using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering;

public enum RainbowDirection { RearToFront, FrontToRear }

/// <summary>Profile-level display effect. Port of DisplayEffect union in models_v2.py.</summary>
public abstract record DisplayEffect;

public sealed record NoDisplayEffect : DisplayEffect;

public sealed record ForegroundRainbowEffect : DisplayEffect
{
    public RainbowDirection Direction { get; init; } = RainbowDirection.RearToFront;

    /// <summary>Cycles per second, 0..2 (0 = static).</summary>
    public double Speed { get; init; } = 0.10;
}

/// <summary>
/// Deterministic complete-width foreground rainbow over a logical framebuffer.
/// Port of src/nextuxlinq/rendering_v2/effects.py.
/// </summary>
public static class DisplayEffects
{
    private const int WheelSteps = 6 * 256;

    private static double PyMod(double value, double modulus)
    {
        double r = value % modulus;
        return r < 0 ? r + modulus : r;
    }

    /// <summary>Packed 0xRRGGBB from the integer six-segment wheel.</summary>
    public static int RainbowRgb(double phase)
    {
        if (double.IsNaN(phase) || double.IsInfinity(phase))
            throw new ArgumentException("Rainbow phase is invalid.");
        int step = ((int)Math.Floor(PyMod(phase, 1.0) * WheelSteps)) % WheelSteps;
        int segment = step / 256;
        int offset = step % 256;
        int inverse = 255 - offset;
        int r, g, b;
        switch (segment)
        {
            case 0: r = 255; g = offset; b = 0; break;
            case 1: r = inverse; g = 255; b = 0; break;
            case 2: r = 0; g = 255; b = offset; break;
            case 3: r = 0; g = inverse; b = 255; break;
            case 4: r = offset; g = 0; b = 255; break;
            default: r = 255; g = 0; b = inverse; break;
        }
        return (r << 16) | (g << 8) | b;
    }

    public static double RainbowPhase(int viewerX, int canvasWidth, double animationTime, ForegroundRainbowEffect effect)
    {
        double temporal = animationTime * effect.Speed;
        double spatial = (double)viewerX / canvasWidth;
        // phase(x,t) = x - t travels toward increasing viewer x (Rear -> Front).
        return effect.Direction == RainbowDirection.RearToFront
            ? spatial - temporal
            : spatial + temporal;
    }

    /// <summary>Apply one effect to a logical framebuffer, returning a new buffer.</summary>
    public static byte[] Apply(byte[] framebuffer, byte[] foregroundMask, DisplayEffect effect,
        double animationTime, int width, int height)
    {
        if (effect is NoDisplayEffect) return framebuffer;
        if (effect is not ForegroundRainbowEffect rainbow)
            throw new ArgumentException("Display effect is invalid.");

        var output = (byte[])framebuffer.Clone();
        var columnColors = new int[width];
        Array.Fill(columnColors, -1);

        for (int y = 0; y < height; y++)
        {
            int rowOffset = y * width;
            for (int x = 0; x < width; x++)
            {
                int pixelIndex = rowOffset + x;
                if (foregroundMask[pixelIndex] == 0) continue;
                int packed = columnColors[x];
                if (packed < 0)
                {
                    int viewerX = width - 1 - x;
                    packed = RainbowRgb(RainbowPhase(viewerX, width, animationTime, rainbow));
                    columnColors[x] = packed;
                }
                int o = pixelIndex * Matrix900.RgbChannels;
                output[o] = (byte)(packed >> 16);
                output[o + 1] = (byte)((packed >> 8) & 0xFF);
                output[o + 2] = (byte)(packed & 0xFF);
            }
        }
        return output;
    }
}
