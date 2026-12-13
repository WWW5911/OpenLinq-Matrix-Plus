using System.Text.Json;
using System.Text.Json.Nodes;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering.Animation;

/// <summary>
/// Reads a per-pixel frames file into a <see cref="FrameAnimation"/>. The format
/// is two horizontal panels that together span the 90×10 canvas:
///
/// <code>
/// {
///   "layout": { "panelA": [60, 10], "panelB": [30, 10], "fps": 14.29 },
///   "frames": [ { "panelA": [[ "#RRGGBB", ... ]×rows], "panelB": [[...]] }, ... ]
/// }
/// </code>
///
/// panelA occupies the left columns, panelB the remaining columns; their widths
/// must sum to 90 and both must be 10 rows tall. Cells are "#RRGGBB" strings.
/// </summary>
public static class FrameAnimationLoader
{
    public sealed class AnimationFormatException : Exception
    {
        public AnimationFormatException(string message) : base(message) { }
    }

    public static FrameAnimation Load(string json)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(json); }
        catch (JsonException ex) { throw new AnimationFormatException($"invalid JSON: {ex.Message}"); }
        if (node is not JsonObject root) throw new AnimationFormatException("animation must be a JSON object.");

        var layout = root["layout"] as JsonObject
            ?? throw new AnimationFormatException("'layout' object is required.");
        var (wA, hA) = ReadSize(layout, "panelA");
        var (wB, hB) = ReadSize(layout, "panelB");
        double fps = (layout["fps"] as JsonValue)?.TryGetValue<double>(out var f) == true ? f : 10.0;

        if (hA != Matrix900.MatrixHeight || hB != Matrix900.MatrixHeight)
            throw new AnimationFormatException($"both panels must be {Matrix900.MatrixHeight} rows tall.");
        if (wA + wB != Matrix900.MatrixWidth)
            throw new AnimationFormatException($"panel widths must sum to {Matrix900.MatrixWidth} (got {wA}+{wB}).");

        var framesNode = root["frames"] as JsonArray
            ?? throw new AnimationFormatException("'frames' array is required.");
        if (framesNode.Count == 0) throw new AnimationFormatException("animation has no frames.");

        var frames = new List<byte[]>(framesNode.Count);
        for (int i = 0; i < framesNode.Count; i++)
        {
            if (framesNode[i] is not JsonObject frame)
                throw new AnimationFormatException($"frames[{i}] must be an object.");
            frames.Add(BuildFrame(frame, i, wA, wB));
        }

        return new FrameAnimation { Fps = fps, DeviceFrames = frames };
    }

    private static byte[] BuildFrame(JsonObject frame, int index, int wA, int wB)
    {
        var buffer = new byte[Matrix900.FrameSize];
        ReadPanel(frame, "panelA", index, wA, columnOffset: 0, buffer);
        ReadPanel(frame, "panelB", index, wB, columnOffset: wA, buffer);
        return buffer;
    }

    private static void ReadPanel(JsonObject frame, string key, int frameIndex, int width, int columnOffset, byte[] buffer)
    {
        var rows = frame[key] as JsonArray
            ?? throw new AnimationFormatException($"frames[{frameIndex}].{key} must be an array of rows.");
        if (rows.Count != Matrix900.MatrixHeight)
            throw new AnimationFormatException($"frames[{frameIndex}].{key} must have {Matrix900.MatrixHeight} rows.");

        for (int y = 0; y < Matrix900.MatrixHeight; y++)
        {
            if (rows[y] is not JsonArray row || row.Count != width)
                throw new AnimationFormatException($"frames[{frameIndex}].{key}[{y}] must have {width} cells.");
            for (int x = 0; x < width; x++)
            {
                string hex = (row[x] as JsonValue)?.TryGetValue<string>(out var s) == true
                    ? s! : throw new AnimationFormatException($"frames[{frameIndex}].{key}[{y}][{x}] must be a color string.");
                Rgb color;
                try { color = Rgb.FromHex(hex); }
                catch (Exception ex) { throw new AnimationFormatException($"frames[{frameIndex}].{key}[{y}][{x}]: {ex.Message}"); }
                int o = (y * Matrix900.MatrixWidth + columnOffset + x) * Matrix900.RgbChannels;
                buffer[o] = color.R; buffer[o + 1] = color.G; buffer[o + 2] = color.B;
            }
        }
    }

    private static (int Width, int Height) ReadSize(JsonObject layout, string key)
    {
        if (layout[key] is not JsonArray arr || arr.Count != 2)
            throw new AnimationFormatException($"layout.{key} must be a [width, height] pair.");
        int w = (arr[0] as JsonValue)?.TryGetValue<int>(out var wi) == true ? wi
            : throw new AnimationFormatException($"layout.{key} width must be an integer.");
        int h = (arr[1] as JsonValue)?.TryGetValue<int>(out var hi) == true ? hi
            : throw new AnimationFormatException($"layout.{key} height must be an integer.");
        return (w, h);
    }
}
