using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering;

public enum TextAlign { Left, Center, Right }

/// <summary>
/// Minimal Milestone-1 renderer: solid fills and single-line bitmap text,
/// producing a *device* framebuffer (the exact 2700 bytes uploaded to the
/// Matrix900). Applies the verified logical-to-device orientation transform
/// device_x = 90 - logical_x - region_width (docs/protocol.md). The full
/// schema-v2 compositor is ported in a later milestone.
/// </summary>
public static class BasicRenderer
{
    public static byte[] RenderSolid(Rgb color)
    {
        var frame = new FrameBuffer();
        frame.Fill(color);
        return frame.ToBytes(); // symmetric: orientation transform is a no-op
    }

    public static byte[] RenderText(string text, Rgb foreground, Rgb background,
        TextAlign align = TextAlign.Center, BitmapFont? font = null)
    {
        font ??= BitmapFont.Legacy5x7;
        text = (text ?? string.Empty).ToUpperInvariant();

        var frame = new FrameBuffer();
        frame.Fill(background);

        int w = font.MeasureWidth(text);
        int h = font.Height;
        if (w <= 0) return frame.ToBytes();

        int y0 = (Matrix900.MatrixHeight - h) / 2;
        if (y0 < 0) y0 = 0;

        int logicalX0 = align switch
        {
            TextAlign.Left => 0,
            TextAlign.Right => Matrix900.MatrixWidth - w,
            _ => (Matrix900.MatrixWidth - w) / 2,
        };
        if (logicalX0 < 0) logicalX0 = 0;

        // Mirror the region origin to device space; interior pixels stay unmirrored.
        int deviceX0 = Matrix900.MatrixWidth - logicalX0 - w;

        int localX = 0;
        bool first = true;
        foreach (var c in text)
        {
            if (!font.TryGetGlyph(c, out var rows)) continue;
            if (!first) localX += 1; // 1px inter-glyph spacing
            first = false;

            int gw = rows[0].Length;
            for (int gy = 0; gy < rows.Length; gy++)
            {
                var row = rows[gy];
                for (int gx = 0; gx < gw; gx++)
                {
                    if (row[gx] != '1') continue;
                    frame.TrySetPixel(deviceX0 + localX + gx, y0 + gy, foreground);
                }
            }
            localX += gw;
        }

        return frame.ToBytes();
    }
}
