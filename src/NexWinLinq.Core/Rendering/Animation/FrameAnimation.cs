using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering.Animation;

/// <summary>
/// A pre-composited per-pixel animation for the 90×10 panel: a sequence of
/// ready-to-display device framebuffers plus a target frame rate. Produced by
/// <see cref="FrameAnimationLoader"/> from an external frames file.
///
/// Playing this on the Matrix900 is host-pushed per-frame streaming — the
/// experimental path. The panel commits each frame over USB (~150 ms), so it
/// cannot keep a high frame rate and playback on the device is intentionally
/// capped; the GUI preview can still play at full speed.
/// </summary>
public sealed class FrameAnimation
{
    public required double Fps { get; init; }

    /// <summary>Each entry is exactly <see cref="Matrix900.FrameSize"/> bytes (RGB888, device order).</summary>
    public required IReadOnlyList<byte[]> DeviceFrames { get; init; }

    public int Count => DeviceFrames.Count;

    /// <summary>Interval between frames in milliseconds, clamped to something sane.</summary>
    public int FrameIntervalMs => Fps > 0 ? Math.Max(1, (int)Math.Round(1000.0 / Fps)) : 1000;

    /// <summary>
    /// The brightest channel (0-255) at or below which a pixel counts as background.
    /// A near-black such as #0E0616 is invisible on a monitor but still lights an LED,
    /// so an "almost black" background glows on the strip. The bundled sakura
    /// background tops out at 22 and its darkest artwork starts at 36.
    /// </summary>
    public const int DarkCutoff = 24;

    /// <summary>A copy in which every pixel no brighter than <paramref name="cutoff"/> is fully off (#000000).</summary>
    public FrameAnimation WithDarkPixelsOff(int cutoff = DarkCutoff)
    {
        var frames = new List<byte[]>(DeviceFrames.Count);
        foreach (var frame in DeviceFrames)
        {
            var dst = (byte[])frame.Clone();
            for (int i = 0; i + 2 < dst.Length; i += Matrix900.RgbChannels)
                if (dst[i] <= cutoff && dst[i + 1] <= cutoff && dst[i + 2] <= cutoff)
                    dst[i] = dst[i + 1] = dst[i + 2] = 0;
            frames.Add(dst);
        }
        return new FrameAnimation { Fps = Fps, DeviceFrames = frames };
    }

    /// <summary>A copy of this animation with every frame mirrored left↔right (if the device shows it reversed).</summary>
    public FrameAnimation MirroredHorizontally()
    {
        var mirrored = new List<byte[]>(DeviceFrames.Count);
        foreach (var frame in DeviceFrames)
        {
            var dst = new byte[frame.Length];
            for (int y = 0; y < Matrix900.MatrixHeight; y++)
                for (int x = 0; x < Matrix900.MatrixWidth; x++)
                {
                    int srcX = Matrix900.MatrixWidth - 1 - x;
                    int s = (y * Matrix900.MatrixWidth + srcX) * Matrix900.RgbChannels;
                    int d = (y * Matrix900.MatrixWidth + x) * Matrix900.RgbChannels;
                    dst[d] = frame[s]; dst[d + 1] = frame[s + 1]; dst[d + 2] = frame[s + 2];
                }
            mirrored.Add(dst);
        }
        return new FrameAnimation { Fps = Fps, DeviceFrames = mirrored };
    }
}
