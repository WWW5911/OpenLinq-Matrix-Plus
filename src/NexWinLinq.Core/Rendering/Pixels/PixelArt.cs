using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Animation;

namespace NexWinLinq.Core.Rendering.Pixels;

/// <summary>A pixel design that cannot be read; the message says exactly where and why.</summary>
public sealed class PixelFormatException : Exception
{
    public PixelFormatException(string message) : base(message) { }
}

/// <summary>
/// One LED of a pixel design. It is either <b>off</b> (no light at all) or <b>on</b> with a
/// colour and its own brightness. Off is kept apart from "a dark colour" on purpose:
/// on the strip only #000000 is unlit, and any other colour, however dark, glows.
/// Turning a pixel off keeps its colour and brightness, so turning it on again restores them.
/// </summary>
public readonly record struct Pixel(bool On, Rgb Color, int Brightness)
{
    public static readonly Pixel Off = new(false, Rgb.Black, 100);

    public static Pixel Lit(Rgb color, int brightness = 100) => new(true, color, Math.Clamp(brightness, 0, 100));

    /// <summary>What the LED is sent: #000000 when off, otherwise the colour scaled by the brightness.</summary>
    public Rgb Output
    {
        get
        {
            if (!On) return Rgb.Black;
            if (Brightness >= 100) return Color;
            return new Rgb(Scale(Color.R), Scale(Color.G), Scale(Color.B));
        }
    }

    private int Scale(byte v) => (int)Math.Round(v * Math.Clamp(Brightness, 0, 100) / 100.0);
}

/// <summary>A change to one pixel or a rectangle of pixels; unset fields stay as they are.</summary>
/// <remarks>
/// Setting a colour or a brightness without saying <see cref="On"/> also switches the pixel on,
/// since that is what "make it red" means. <c>On = false</c> switches it off and keeps the rest.
/// </remarks>
public sealed record PixelEdit
{
    public required int X { get; init; }
    public required int Y { get; init; }
    /// <summary>Inclusive far corner of a rectangle; omit for a single pixel.</summary>
    public int? X2 { get; init; }
    public int? Y2 { get; init; }
    public Rgb? Color { get; init; }
    public int? Brightness { get; init; }
    public bool? On { get; init; }

    public Pixel ApplyTo(Pixel p)
    {
        var color = Color ?? p.Color;
        int brightness = Brightness is int b ? Math.Clamp(b, 0, 100) : p.Brightness;
        bool on = On ?? (Color is not null || Brightness is not null || p.On);
        return new Pixel(on, color, brightness);
    }
}

/// <summary>One 90×10 picture plus how many animation steps it stays on screen.</summary>
public sealed class PixelFrame
{
    public const int Width = Matrix900.MatrixWidth, Height = Matrix900.MatrixHeight;

    private readonly Pixel[] _cells;

    public PixelFrame() { _cells = new Pixel[Width * Height]; Array.Fill(_cells, Pixel.Off); }
    private PixelFrame(Pixel[] cells, int hold) { _cells = cells; Hold = hold; }

    /// <summary>How many steps (1 / fps each) this frame is shown before the next one.</summary>
    public int Hold { get; set; } = 1;

    public Pixel this[int x, int y]
    {
        get => _cells[Index(x, y)];
        set => _cells[Index(x, y)] = value;
    }

    public PixelFrame Clone() => new((Pixel[])_cells.Clone(), Hold);

    public IEnumerable<Pixel> Cells => _cells;

    /// <summary>
    /// Apply edits in order. Throws <see cref="PixelFormatException"/> for a pixel outside the
    /// strip (x 0–89, y 0–9), before anything is changed.
    /// </summary>
    public void Apply(IEnumerable<PixelEdit> edits)
    {
        var list = edits.ToList();
        foreach (var e in list) CheckEdit(e);
        foreach (var e in list)
        {
            int x2 = e.X2 ?? e.X, y2 = e.Y2 ?? e.Y;
            for (int y = Math.Min(e.Y, y2); y <= Math.Max(e.Y, y2); y++)
                for (int x = Math.Min(e.X, x2); x <= Math.Max(e.X, x2); x++)
                    this[x, y] = e.ApplyTo(this[x, y]);
        }
    }

    /// <summary>The frame as the device expects it (RGB888, the order the app's preview shows).</summary>
    public byte[] ToDeviceFrame()
    {
        var buffer = new byte[Matrix900.FrameSize];
        for (int i = 0; i < _cells.Length; i++)
        {
            var c = _cells[i].Output;
            buffer[i * 3] = c.R; buffer[i * 3 + 1] = c.G; buffer[i * 3 + 2] = c.B;
        }
        return buffer;
    }

    /// <summary>A plain device frame read back: lit LEDs on at full brightness, #000000 off.</summary>
    public static PixelFrame FromDeviceFrame(byte[] frame)
    {
        var f = new PixelFrame();
        for (int i = 0; i < f._cells.Length; i++)
        {
            byte r = frame[i * 3], g = frame[i * 3 + 1], b = frame[i * 3 + 2];
            f._cells[i] = r == 0 && g == 0 && b == 0 ? Pixel.Off : Pixel.Lit(new Rgb(r, g, b));
        }
        return f;
    }

    private static int Index(int x, int y)
    {
        if ((uint)x >= Width || (uint)y >= Height)
            throw new PixelFormatException($"pixel ({x}, {y}) is outside the strip: x must be 0–{Width - 1}, y 0–{Height - 1}.");
        return y * Width + x;
    }

    private static void CheckEdit(PixelEdit e)
    {
        Index(e.X, e.Y);
        Index(e.X2 ?? e.X, e.Y2 ?? e.Y);
        if (e.Brightness is < 0 or > 100)
            throw new PixelFormatException($"brightness {e.Brightness} at ({e.X}, {e.Y}) must be 0–100.");
    }
}

/// <summary>
/// A pixel animation (one frame = a still picture): what the AI designs through the MCP
/// and what the pixel editor edits. It converts to the app's frames file, which also keeps
/// this editable form under "pixels" so it can be opened and changed again later.
/// </summary>
public sealed class PixelAnimation
{
    public const double MinFps = 0.2, MaxFps = 4.5, StableFps = 4.0;
    /// <summary>Frames after holds are expanded; keeps files and uploads reasonable.</summary>
    public const int MaxSteps = 600;

    public double Fps { get; set; } = 2.0;
    public List<PixelFrame> Frames { get; } = new();

    /// <summary>
    /// The palette letters the designer chose ("p" for pink …), reused when the design is written
    /// back as text, so an AI reading its own design sees its own letters.
    /// </summary>
    public Dictionary<Pixel, string> KeyHints { get; } = new();

    public int Steps => Frames.Sum(f => Math.Max(1, f.Hold));

    public static PixelAnimation Blank(int frames = 1, double fps = 2.0)
    {
        var a = new PixelAnimation { Fps = fps };
        for (int i = 0; i < Math.Max(1, frames); i++) a.Frames.Add(new PixelFrame());
        return a;
    }

    public PixelAnimation Clone()
    {
        var a = new PixelAnimation { Fps = Fps };
        a.Frames.AddRange(Frames.Select(f => f.Clone()));
        foreach (var (p, k) in KeyHints) a.KeyHints[p] = k;
        return a;
    }

    /// <summary>The playable animation: each frame repeated <see cref="PixelFrame.Hold"/> times.</summary>
    public FrameAnimation ToFrameAnimation()
    {
        Validate();
        var frames = new List<byte[]>(Steps);
        foreach (var f in Frames)
        {
            var bytes = f.ToDeviceFrame();
            for (int i = 0; i < Math.Max(1, f.Hold); i++) frames.Add(bytes);
        }
        return new FrameAnimation { Fps = Fps, DeviceFrames = frames };
    }

    public void Validate()
    {
        if (Frames.Count == 0) throw new PixelFormatException("the animation has no frames.");
        if (double.IsNaN(Fps) || Fps < MinFps || Fps > MaxFps)
            throw new PixelFormatException($"fps {Fps.ToString(CultureInfo.InvariantCulture)} must be {MinFps}–{MaxFps}.");
        if (Steps > MaxSteps)
            throw new PixelFormatException($"{Steps} steps (frames × hold) is more than the {MaxSteps} allowed.");
    }

    // ---- the app's frames file ------------------------------------------------------

    /// <summary>
    /// The frames file the app plays (panelA = the 60-LED piece, panelB = the 30-LED piece),
    /// with the editable pixel form kept under "pixels".
    /// </summary>
    public string ToFileJson()
    {
        Validate();
        int wA = Matrix900.FirstSegmentColumns, wB = Matrix900.MatrixWidth - wA;
        var frames = new JsonArray();
        foreach (var f in Frames)
        {
            var frame = new JsonObject { ["panelA"] = Panel(f, 0, wA), ["panelB"] = Panel(f, wA, wB) };
            for (int i = 0; i < Math.Max(1, f.Hold); i++) frames.Add(frame.DeepClone());
        }
        var root = new JsonObject
        {
            ["layout"] = new JsonObject
            {
                ["panelA"] = new JsonArray(wA, Matrix900.MatrixHeight),
                ["panelB"] = new JsonArray(wB, Matrix900.MatrixHeight),
                ["fps"] = Fps,
            },
            ["frames"] = frames,
            ["pixels"] = ToPaletteJson(),
        };
        return root.ToJsonString();
    }

    private static JsonArray Panel(PixelFrame f, int from, int width)
    {
        var rows = new JsonArray();
        for (int y = 0; y < PixelFrame.Height; y++)
        {
            var row = new JsonArray();
            for (int x = from; x < from + width; x++) row.Add(f[x, y].Output.ToHex());
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>
    /// Read a frames file: its "pixels" form when it has one (exact, off kept apart from dark),
    /// otherwise its frames (lit LEDs on at full brightness, #000000 off, repeats as holds).
    /// </summary>
    public static PixelAnimation FromFileJson(string json)
    {
        if (JsonNode.Parse(json) is JsonObject root && root["pixels"] is JsonObject pixels)
            return FromPaletteJson(pixels);

        var played = FrameAnimationLoader.Load(json);
        // A plain file's own rate is often far above what the strip can show (the sakura file says 14.29);
        // the app plays at its own speed setting, so a copy starts at a speed that runs smoothly.
        var a = new PixelAnimation { Fps = Math.Clamp(played.Fps, MinFps, StableFps) };
        byte[]? previous = null;
        foreach (var bytes in played.DeviceFrames)
        {
            if (previous is not null && bytes.AsSpan().SequenceEqual(previous)) { a.Frames[^1].Hold++; continue; }
            a.Frames.Add(PixelFrame.FromDeviceFrame(bytes));
            previous = bytes;
        }
        return a;
    }

    // ---- palette text: the form an AI reads and writes --------------------------------

    /// <summary>
    /// Palette form: <c>{"fps", "palette": {"p": "#F0508C", "d": "#F0508C@30"}, "frames": [{"rows": [10 × 90 chars], "hold": 1}]}</c>.
    /// Every key has the same length (one character normally); a row has 90 keys. A key made of
    /// dots (".") is an LED switched off. "@NN" is the pixel's brightness in percent (default 100).
    /// </summary>
    public JsonObject ToPaletteJson()
    {
        var styles = Frames.SelectMany(f => f.Cells).Where(p => p.On)
            .GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        int keyLength = styles.Count <= KeyAlphabet.Length ? 1 : 2;
        if (styles.Count > KeyAlphabet.Length * KeyAlphabet.Length)
            throw new PixelFormatException($"{styles.Count} different pixel styles is too many to write as text.");

        var keys = new Dictionary<Pixel, string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var style in styles)                       // the designer's own letters first
            if (KeyHints.TryGetValue(style, out var hint) && hint.Length == keyLength && used.Add(hint))
                keys[style] = hint;
        int next = 0;
        foreach (var style in styles)
        {
            if (keys.ContainsKey(style)) continue;
            string key;
            do
            {
                key = keyLength == 1 ? KeyAlphabet[next].ToString()
                    : $"{KeyAlphabet[next / KeyAlphabet.Length]}{KeyAlphabet[next % KeyAlphabet.Length]}";
                next++;
            } while (!used.Add(key));
            keys[style] = key;
        }
        var palette = new JsonObject();
        foreach (var style in styles) palette[keys[style]] = StyleText(style);
        string off = new('.', keyLength);

        var frames = new JsonArray();
        foreach (var f in Frames)
        {
            var rows = new JsonArray();
            for (int y = 0; y < PixelFrame.Height; y++)
            {
                var sb = new StringBuilder(PixelFrame.Width * keyLength);
                for (int x = 0; x < PixelFrame.Width; x++)
                    sb.Append(f[x, y].On ? keys[f[x, y]] : off);
                rows.Add(sb.ToString());
            }
            var frame = new JsonObject { ["rows"] = rows };
            if (f.Hold > 1) frame["hold"] = f.Hold;
            frames.Add(frame);
        }
        return new JsonObject { ["fps"] = Fps, ["palette"] = palette, ["frames"] = frames };
    }

    /// <summary>Read the palette form (see <see cref="ToPaletteJson"/>), with precise errors.</summary>
    public static PixelAnimation FromPaletteJson(JsonObject root)
    {
        var a = new PixelAnimation();
        if (root["fps"] is JsonValue fv)
        {
            if (!fv.TryGetValue<double>(out var fps)) throw new PixelFormatException("'fps' must be a number.");
            a.Fps = fps;
        }

        var styles = new Dictionary<string, Pixel>(StringComparer.Ordinal);
        int keyLength = 1;
        if (root["palette"] is JsonObject palette)
        {
            foreach (var (key, value) in palette)
            {
                if (key.Length is < 1 or > 2) throw new PixelFormatException($"palette key \"{key}\" must be 1 or 2 characters.");
                if (key.All(c => c == '.')) throw new PixelFormatException($"palette key \"{key}\" is reserved: dots mean an LED that is off.");
                if (styles.Count == 0) keyLength = key.Length;
                else if (key.Length != keyLength) throw new PixelFormatException("all palette keys must have the same length.");
                string text = (value as JsonValue)?.TryGetValue<string>(out var s) == true ? s!
                    : throw new PixelFormatException($"palette[\"{key}\"] must be a string like \"#FF8800\" or \"#FF8800@40\".");
                styles[key] = ParseStyle(text, $"palette[\"{key}\"]");
                a.KeyHints.TryAdd(styles[key], key);
            }
        }
        else if (root["palette"] is not null) throw new PixelFormatException("'palette' must be an object of key → colour.");

        if (root["frames"] is not JsonArray frames || frames.Count == 0)
            throw new PixelFormatException("'frames' must be a non-empty array.");
        string off = new('.', keyLength);
        for (int i = 0; i < frames.Count; i++)
        {
            JsonArray? rows;
            int hold = 1;
            switch (frames[i])
            {
                case JsonArray arr: rows = arr; break;
                case JsonObject obj:
                    rows = obj["rows"] as JsonArray ?? throw new PixelFormatException($"frames[{i}] needs \"rows\".");
                    if (obj["hold"] is JsonValue hv)
                    {
                        if (!hv.TryGetValue<int>(out hold) || hold < 1) throw new PixelFormatException($"frames[{i}].hold must be a whole number ≥ 1.");
                    }
                    break;
                default: throw new PixelFormatException($"frames[{i}] must be {{\"rows\": [...]}} or an array of rows.");
            }
            if (rows.Count != PixelFrame.Height)
                throw new PixelFormatException($"frames[{i}] has {rows.Count} rows; it needs exactly {PixelFrame.Height}.");

            var frame = new PixelFrame { Hold = hold };
            for (int y = 0; y < PixelFrame.Height; y++)
            {
                string row = (rows[y] as JsonValue)?.TryGetValue<string>(out var r) == true ? r!
                    : throw new PixelFormatException($"frames[{i}].rows[{y}] must be a string.");
                if (row.Length != PixelFrame.Width * keyLength)
                    throw new PixelFormatException(
                        $"frames[{i}].rows[{y}] is {row.Length} characters; it needs {PixelFrame.Width * keyLength} " +
                        $"({PixelFrame.Width} pixels × {keyLength}).");
                for (int x = 0; x < PixelFrame.Width; x++)
                {
                    string key = row.Substring(x * keyLength, keyLength);
                    if (key == off) continue;
                    frame[x, y] = styles.TryGetValue(key, out var p) ? p
                        : throw new PixelFormatException($"frames[{i}].rows[{y}] column {x}: \"{key}\" is not in the palette (use \"{off}\" for off).");
                }
            }
            a.Frames.Add(frame);
        }
        a.Validate();
        return a;
    }

    /// <summary>"#RRGGBB" or "#RRGGBB@NN" (brightness percent).</summary>
    public static Pixel ParseStyle(string text, string where)
    {
        string hex = text.Trim();
        int brightness = 100;
        int at = hex.IndexOf('@');
        if (at >= 0)
        {
            if (!int.TryParse(hex[(at + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out brightness)
                || brightness is < 0 or > 100)
                throw new PixelFormatException($"{where}: brightness after @ must be 0–100 (got \"{text}\").");
            hex = hex[..at];
        }
        try { return Pixel.Lit(Rgb.FromHex(hex), brightness); }
        catch (Exception) { throw new PixelFormatException($"{where}: \"{text}\" is not a colour; use \"#RRGGBB\" or \"#RRGGBB@NN\"."); }
    }

    public static string StyleText(Pixel p) => p.Brightness >= 100 ? p.Color.ToHex() : $"{p.Color.ToHex()}@{p.Brightness}";

    // Keys an AI can type without escaping; '.' is reserved for "off".
    private const string KeyAlphabet =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#*+=-~^%&$!?:;<>/|()[]{}_'`,";

    // ---- what a designer should know -----------------------------------------------

    /// <summary>
    /// Plain-language notes on things that look different on the strip than the designer may
    /// expect: lit pixels too dark to read as anything but a faint glow, pixels that are on but
    /// send #000000 (so they are unlit), and speeds that may stall.
    /// </summary>
    public IReadOnlyList<string> Diagnose()
    {
        var notes = new List<string>();
        int glow = 0, dark = 0;
        (int F, int X, int Y, Pixel P)? glowAt = null, darkAt = null;
        for (int f = 0; f < Frames.Count; f++)
            for (int y = 0; y < PixelFrame.Height; y++)
                for (int x = 0; x < PixelFrame.Width; x++)
                {
                    var p = Frames[f][x, y];
                    if (!p.On) continue;
                    var o = p.Output;
                    int max = Math.Max(o.R, Math.Max(o.G, o.B));
                    if (max == 0) { dark++; darkAt ??= (f, x, y, p); }
                    else if (max <= FrameAnimation.DarkCutoff) { glow++; glowAt ??= (f, x, y, p); }
                }
        if (glowAt is { } g)
            notes.Add($"{glow} pixel(s) are ON with a very dark output (e.g. frame {g.F} ({g.X},{g.Y}) {StyleText(g.P)} → {g.P.Output.ToHex()}). " +
                      "On the strip they glow faintly; they are NOT dark. Switch them off if you meant no light.");
        if (darkAt is { } d)
            notes.Add($"{dark} pixel(s) are ON but send #000000 (black colour or brightness 0, e.g. frame {d.F} ({d.X},{d.Y})), " +
                      "so they are unlit, exactly like off pixels.");
        if (Fps > StableFps)
            notes.Add($"{Fps.ToString(CultureInfo.InvariantCulture)} fps is above {StableFps}: the strip may stutter now and then.");
        return notes;
    }
}
