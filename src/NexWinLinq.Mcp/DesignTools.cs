using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NexWinLinq.Core;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Pixels;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.Mcp;

/// <summary>
/// The MCP tool set: an AI designs pixel animations and widget layouts, looks at a picture of
/// the result, and hands it to the running app, which saves it to 我的畫面 and plays it.
/// Designs being worked on are kept by name in this process until they are shown.
/// </summary>
public sealed class DesignTools
{
    /// <summary>Black and "off" are different things on an LED strip, and a designer must know it.</summary>
    public const string LedColorRule =
        "LED colors: only an LED that is OFF (or sends #000000) gives no light. Any other color, " +
        "however dark, lights the LED: a near-black such as #0A0514 shows as a faint glow on the strip, " +
        "not as black. Switch pixels off for an unlit background or gaps; use a dim color only when a " +
        "faint glow is intended. Dark values are far more visible on LEDs than on a monitor.";

    private const string ColorNote = " Only off / #000000 gives no light; any other color, even near-black, glows.";

    public static readonly string Instructions =
        $"Design lighting for the user's {AppInfo.Name} strip (Phanteks Matrix900: 90×10 RGB LEDs in two pieces, " +
        "60 + 30 wide). Call design_guide first. Pixel animations: create_animation → edit_pixels / edit_frames / " +
        "write_frames → preview_animation (look at the picture) → show_animation (saves to the user's 我的畫面 and plays it). " +
        "Live widgets (clock, date, sensors, text): show_design or the quick show_* tools. " + LedColorRule;

    public const string Guide = """
        # Designing for the strip

        ## The strip
        - 90 × 10 RGB LEDs. x = 0–89 left → right as the app's preview shows it; y = 0–9 top → bottom.
        - Two physical pieces with a gap between them: x 0–59 (60 wide) and x 60–89 (30 wide).
          Anything crossing from x 59 to x 60 is split by the gap: keep text and small shapes inside one piece.
        - Only 10 pixels tall: shapes must be bold and simple; pixel text needs about 4–6 px per letter.

        ## Light, black and off
        - Every pixel is either OFF (no light) or ON with a color and its own brightness 0–100 %.
        - Only OFF (or an output of #000000) is dark. An ON pixel with a near-black color still glows
          faintly: on the strip it is NOT black. Never paint a "black" background — switch those pixels off.
        - LEDs are light sources: dim values look far brighter than on a screen, and small differences
          between dark colors disappear. 10–30 % brightness already reads clearly; use it for depth and glow.
        - Saturated colors (pink, red, orange, cyan, green, violet) look best. Full white is very bright.
        - The user's master brightness applies on top of each pixel's brightness.

        ## Motion
        - The app sends each frame to the strip over USB: 0.2–4.5 frames per second, reliable up to 4.0.
        - Design for 1–4 fps: clear steps and few frames; use "hold" to keep a frame longer instead of copying it.
        - Animations loop forever, so make the last frame lead back into the first. At most 600 steps (frames × hold).
        - A still picture is an animation with one frame.

        ## Workflow
        1. create_animation: start a design under a name, from text frames (palette + rows), blank frames,
           or a copy of an existing scene (copy_from, e.g. "櫻花動畫").
        2. edit_pixels (single pixels or rectangles: color, brightness, on/off), edit_frames (duplicate, insert,
           delete, move, hold, fps) and write_frames (whole frames as text).
        3. preview_animation: a picture of frames as they look on the strip. Off LEDs are tiny grey marks;
           dim pixels show as the dim glow they really are. Look at it, fix, repeat.
        4. show_animation: saves the design to the user's 我的畫面 (My scenes) and plays it on the strip.
           Showing again under the same name updates it. get_animation returns any design as text to edit.

        ## Text frames (palette form)
        {"fps": 2,
         "palette": {"p": "#F0508C", "d": "#F0508C@30", "w": "#FFFFFF"},
         "frames": [ {"rows": ["<90 characters>", … 10 rows], "hold": 1}, … ]}
        - One character per pixel; "." is an LED that is OFF. Palette keys are single characters.
        - "#RRGGBB@NN" is that color at NN % brightness (default 100).
        - Every row must be exactly 90 characters; errors name the frame, row and column.

        ## Live widgets instead of pixels
        Clocks, dates, sensor readings and scrolling text are drawn by the app every second: use the quick
        tools (show_clock, show_text, show_metric …) or show_design with a schema-v2 profile (see get_status
        for the current one). preview_design shows a picture of a profile before it goes on the strip.
        """;

    private readonly AppLink _app;
    private readonly SceneLibrary _library;
    private readonly string? _animationsFolder;
    private readonly Dictionary<string, PixelAnimation> _drafts = new(StringComparer.OrdinalIgnoreCase);
    private ISystemMetricsProvider? _metrics;
    private readonly Func<ISystemMetricsProvider> _createMetrics;

    /// <param name="library">我的畫面 (default: the user's); <paramref name="animationsFolder"/>: the built-in animations.</param>
    public DesignTools(AppLink app, Func<ISystemMetricsProvider> createMetrics, SceneLibrary? library = null, string? animationsFolder = null)
    {
        _app = app;
        _createMetrics = createMetrics;
        _library = library ?? new SceneLibrary();
        _animationsFolder = animationsFolder;
    }

    public ToolRegistry Build()
    {
        var reg = new ToolRegistry();

        Add(reg, "design_guide", "Read this first: the strip's size and two pieces, black vs. off, what LEDs look like, " +
            "speed limits, and how to write pixel frames.", Obj(), _ => Task.FromResult<ToolOutput>(Guide));

        // ---- pixel animations ---------------------------------------------------------------

        Add(reg, "create_animation",
            "Start a pixel design under a name (replaces an unsaved design of that name). Give exactly one of: " +
            "'frames' with a 'palette' (text frames), 'blank_frames' (all LEDs off), or 'copy_from' (an existing " +
            "animation or saved design by name, e.g. \"櫻花動畫\"). Nothing reaches the strip until show_animation.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "Name of the design; it becomes the name in the user's 我的畫面."),
                ["fps"] = Prop("number", "Frames per second, 0.2–4.5 (reliable up to 4.0). Default 2."),
                ["palette"] = PaletteSchema(),
                ["frames"] = FramesSchema(),
                ["blank_frames"] = Prop("integer", "Start with this many frames, all LEDs off."),
                ["copy_from"] = Prop("string", "Start from a copy of this animation (see list_scenes)."),
            }, "name"),
            args =>
            {
                string name = ReqStr(args, "name");
                PixelAnimation a;
                int given = (args["frames"] is not null ? 1 : 0) + (args["blank_frames"] is not null ? 1 : 0) + (args["copy_from"] is not null ? 1 : 0);
                if (given > 1) throw new ArgumentException("give only one of 'frames', 'blank_frames' or 'copy_from'.");
                if (args["frames"] is not null)
                    a = PixelAnimation.FromPaletteJson(new JsonObject
                    {
                        ["fps"] = args["fps"]?.DeepClone() ?? 2.0,
                        ["palette"] = args["palette"]?.DeepClone(),
                        ["frames"] = args["frames"]!.DeepClone(),
                    });
                else if (Str(args, "copy_from", null) is { } source)
                    a = Load(source).Clone();
                else
                    a = PixelAnimation.Blank(Math.Clamp(Int(args, "blank_frames") ?? 1, 1, PixelAnimation.MaxSteps));
                if (Dbl(args, "fps") is double fps) a.Fps = fps;
                a.Validate();
                _drafts[name] = a;
                return Task.FromResult<ToolOutput>($"Created \"{name}\": {Summary(a)}{Notes(a)}");
            });

        Add(reg, "edit_pixels",
            "Change pixels in one or more frames: each change sets one pixel (x, y) or a rectangle (x, y to x2, y2), " +
            "with any of color, brightness (0–100) and on (false = LED off, keeping its color for later). " +
            "Setting a color or brightness switches the pixel on.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "The design to edit."),
                ["frames"] = FrameSelector("Which frames: a frame number, a list, or \"all\". Default: frame 0 when there is only one frame."),
                ["pixels"] = new JsonObject
                {
                    ["type"] = "array",
                    ["description"] = "Changes, applied in order.",
                    ["items"] = Obj(new JsonObject
                    {
                        ["x"] = Prop("integer", "0–89 (0–59 is the 60-LED piece, 60–89 the 30-LED piece)."),
                        ["y"] = Prop("integer", "0–9, top to bottom."),
                        ["x2"] = Prop("integer", "Optional far corner of a rectangle (inclusive)."),
                        ["y2"] = Prop("integer", "Optional far corner of a rectangle (inclusive)."),
                        ["color"] = Prop("string", "#RRGGBB." + ColorNote),
                        ["brightness"] = Prop("integer", "This pixel's brightness, 0–100 %."),
                        ["on"] = Prop("boolean", "false switches the LED off (no light); true switches it back on."),
                    }, "x", "y"),
                },
            }, "name", "pixels"),
            args =>
            {
                string name = ReqStr(args, "name");
                var a = Load(name);
                var frames = SelectFrames(a, args["frames"], defaultAllWhenSingle: true);
                var edits = ParseEdits(args["pixels"]);
                var copy = a.Clone();
                foreach (int f in frames) copy.Frames[f].Apply(edits);
                _drafts[name] = copy;
                return Task.FromResult<ToolOutput>(
                    $"Applied {edits.Count} change(s) to frame(s) {string.Join(", ", frames)} of \"{name}\". {Summary(copy)}{Notes(copy)}");
            });

        Add(reg, "edit_frames",
            "Rearrange frames or change timing: duplicate (copies inserted after 'index'), insert_blank (at 'index'), " +
            "delete, move (from 'index' to 'to'), set_hold ('hold' steps for 'index' or all), set_fps.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "The design to edit."),
                ["action"] = Enum("What to do.", "duplicate", "insert_blank", "delete", "move", "set_hold", "set_fps"),
                ["index"] = Prop("integer", "The frame number the action is about (0-based)."),
                ["count"] = Prop("integer", "How many frames to duplicate / insert / delete (default 1)."),
                ["to"] = Prop("integer", "For move: the new position."),
                ["hold"] = Prop("integer", "For set_hold: steps to keep the frame (≥ 1). Omit 'index' for all frames."),
                ["fps"] = Prop("number", "For set_fps: 0.2–4.5."),
            }, "name", "action"),
            args =>
            {
                string name = ReqStr(args, "name");
                var a = Load(name).Clone();
                string action = ReqStr(args, "action");
                int count = Math.Max(1, Int(args, "count") ?? 1);
                int? index = Int(args, "index");
                int Need(int? i, int max) => i is int v && v >= 0 && v <= max
                    ? v : throw new ArgumentException($"'index' must be 0–{max} for {action}.");
                switch (action)
                {
                    case "duplicate":
                    {
                        int i = Need(index, a.Frames.Count - 1);
                        a.Frames.InsertRange(i + 1, Enumerable.Range(0, count).Select(_ => a.Frames[i].Clone()));
                        break;
                    }
                    case "insert_blank":
                        a.Frames.InsertRange(Need(index ?? a.Frames.Count, a.Frames.Count), Enumerable.Range(0, count).Select(_ => new PixelFrame()));
                        break;
                    case "delete":
                    {
                        int i = Need(index, a.Frames.Count - 1);
                        int n = Math.Min(count, a.Frames.Count - i);
                        if (n >= a.Frames.Count) throw new ArgumentException("an animation needs at least one frame.");
                        a.Frames.RemoveRange(i, n);
                        break;
                    }
                    case "move":
                    {
                        int i = Need(index, a.Frames.Count - 1);
                        int to = Int(args, "to") is int t && t >= 0 && t < a.Frames.Count ? t
                            : throw new ArgumentException($"'to' must be 0–{a.Frames.Count - 1}.");
                        var f = a.Frames[i];
                        a.Frames.RemoveAt(i);
                        a.Frames.Insert(to, f);
                        break;
                    }
                    case "set_hold":
                    {
                        int hold = Int(args, "hold") is int h && h >= 1 ? h : throw new ArgumentException("'hold' must be a whole number ≥ 1.");
                        if (index is null) foreach (var f in a.Frames) f.Hold = hold;
                        else a.Frames[Need(index, a.Frames.Count - 1)].Hold = hold;
                        break;
                    }
                    case "set_fps":
                        a.Fps = Dbl(args, "fps") ?? throw new ArgumentException("'fps' is required for set_fps.");
                        break;
                    default: throw new ArgumentException($"unknown action '{action}'.");
                }
                a.Validate();
                _drafts[name] = a;
                return Task.FromResult<ToolOutput>($"Done: {action} on \"{name}\". {Summary(a)}{Notes(a)}");
            });

        Add(reg, "write_frames",
            "Write whole frames as text (palette form) into a design: inserted at 'at' (default: the end), " +
            "or replacing the frames from 'at' on when replace is true.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "The design to change."),
                ["palette"] = PaletteSchema(),
                ["frames"] = FramesSchema(),
                ["at"] = Prop("integer", "Frame number to insert / replace at (default: after the last frame)."),
                ["replace"] = Prop("boolean", "Replace existing frames instead of inserting (default false)."),
            }, "name", "frames"),
            args =>
            {
                string name = ReqStr(args, "name");
                var a = Load(name).Clone();
                var written = PixelAnimation.FromPaletteJson(new JsonObject
                {
                    ["fps"] = a.Fps,
                    ["palette"] = args["palette"]?.DeepClone(),
                    ["frames"] = args["frames"]!.DeepClone(),
                });
                int at = Int(args, "at") ?? a.Frames.Count;
                if (at < 0 || at > a.Frames.Count) throw new ArgumentException($"'at' must be 0–{a.Frames.Count}.");
                if (Bool(args, "replace", false))
                {
                    int n = Math.Min(written.Frames.Count, a.Frames.Count - at);
                    a.Frames.RemoveRange(at, n);
                }
                a.Frames.InsertRange(at, written.Frames);
                foreach (var (p, k) in written.KeyHints) a.KeyHints.TryAdd(p, k);
                a.Validate();
                _drafts[name] = a;
                return Task.FromResult<ToolOutput>($"Wrote {written.Frames.Count} frame(s) at {at} in \"{name}\". {Summary(a)}{Notes(a)}");
            });

        Add(reg, "get_animation",
            "Return a design as text (palette form): the one being worked on, one in 我的畫面, or a built-in. " +
            "Use it to see exact pixels before editing.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "The design."),
                ["frames"] = FrameSelector("Only these frames (default all)."),
            }, "name"),
            args =>
            {
                var a = Load(ReqStr(args, "name"));
                var part = new PixelAnimation { Fps = a.Fps };
                foreach (var (p, k) in a.KeyHints) part.KeyHints[p] = k;
                part.Frames.AddRange(SelectFrames(a, args["frames"], defaultAllWhenSingle: false, defaultAll: true).Select(i => a.Frames[i]));
                return Task.FromResult<ToolOutput>($"{Summary(a)}\n{part.ToPaletteJson().ToJsonString()}");
            });

        Add(reg, "preview_animation",
            "A picture of the design as it looks on the strip, one row per frame (up to 12; the 60- and 30-LED pieces side by side). " +
            "Off LEDs are tiny grey marks; dim pixels appear as the faint glow they really are. Nothing is sent to the strip.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "The design."),
                ["frames"] = FrameSelector("Frames to draw (default: up to 12 spread over the animation)."),
            }, "name"),
            args =>
            {
                var a = Load(ReqStr(args, "name"));
                var picked = args["frames"] is null ? Spread(a.Frames.Count, 12) : SelectFrames(a, args["frames"], false).Take(12).ToList();
                byte[] png = LedPicture.Render(picked.Select(i => a.Frames[i].ToDeviceFrame()).ToList());
                return Task.FromResult(new ToolOutput($"Frames shown, top to bottom: {string.Join(", ", picked)}. {Summary(a)}{Notes(a)}", png));
            });

        Add(reg, "show_animation",
            "Save the design to the user's 我的畫面 (My scenes) under its name and play it on the strip. " +
            "Saving again under the same name updates it. The user can pick it again any time in the app.",
            Obj(new JsonObject
            {
                ["name"] = Prop("string", "The design to show."),
                ["fps"] = Prop("number", "Optional playback speed, 0.2–4.5 (reliable up to 4.0)."),
            }, "name"),
            async args =>
            {
                string name = ReqStr(args, "name");
                var a = Load(name).Clone();
                if (Dbl(args, "fps") is double fps) a.Fps = fps;
                a.Validate();
                _drafts[name] = a;
                var entry = _library.SaveAnimation(name, a.ToFileJson());
                await _app.SendAsync(new JsonObject
                {
                    ["op"] = "show", ["kind"] = "animation", ["path"] = entry.Path, ["fps"] = a.Fps, ["by"] = "ai",
                }).ConfigureAwait(false);
                return $"Playing \"{entry.Title}\" on the strip, saved in 我的畫面. {Summary(a)}{Notes(a)}";
            });

        // ---- widget layouts ----------------------------------------------------------------

        Add(reg, "preview_design",
            "A picture of a schema-v2 profile (widgets: text, clock, date, sensors, icons …) as it would look on the strip now. " +
            "Nothing is sent to the strip. " + LedColorRule,
            Obj(new JsonObject { ["profile"] = ProfileSchema() }, "profile"),
            args =>
            {
                var profile = ParseProfile(args);
                var frame = new Compositor().Render(profile, DateTimeOffset.Now, 0, Metrics().Sample()).DeviceFramebuffer;
                return Task.FromResult(new ToolOutput("Preview of the profile (the 60- and 30-LED pieces side by side).",
                    LedPicture.Render(new[] { frame })));
            });

        Add(reg, "show_design",
            "Put a schema-v2 profile on the strip. With a name it is also saved to the user's 我的畫面. " + LedColorRule,
            Obj(new JsonObject
            {
                ["profile"] = ProfileSchema(),
                ["name"] = Prop("string", "Optional: save under this name in 我的畫面."),
            }, "profile"),
            async args =>
            {
                var profile = ParseProfile(args);
                if (Str(args, "name", null) is { Length: > 0 } name)
                {
                    var existing = _library.Find(name);
                    var entry = _library.SaveDesign(name, profile, existing is { Kind: SceneKind.Design } ? existing.Path : null);
                    await _app.SendAsync(new JsonObject { ["op"] = "show", ["kind"] = "design", ["path"] = entry.Path, ["by"] = "ai" }).ConfigureAwait(false);
                    return $"Showing \"{entry.Title}\", saved in 我的畫面.";
                }
                await ShowProfileAsync(profile, "AI design").ConfigureAwait(false);
                return "Showing the design on the strip (not saved; give a name to keep it).";
            });

        AddQuick(reg, "show_text", "Show static text (90×10, keep it short).",
            new JsonObject
            {
                ["text"] = Prop("string", "The text."),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
                ["align"] = Enum("Horizontal alignment.", "center", "start", "end"),
            }, new[] { "text" },
            a => ScenePresets.Text(ReqStr(a, "text"), Str(a, "color", "#FFFFFF")!, ParseAlign(Str(a, "align", "center")!)));

        AddQuick(reg, "show_clock", "Show a clock (updated by the app every second).",
            new JsonObject
            {
                ["format"] = Enum("Clock format.", "hour24", "hour12"),
                ["showSeconds"] = Prop("boolean", "Include seconds."),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
            }, Array.Empty<string>(),
            a => Full("clock", new ClockSettings
            {
                Format = Str(a, "format", "hour24") == "hour12" ? ClockFormat.Hour12 : ClockFormat.Hour24,
                ShowSeconds = Bool(a, "showSeconds", false),
                Color = Str(a, "color", "#FFFFFF")!,
            }));

        AddQuick(reg, "show_date", "Show today's date.",
            new JsonObject
            {
                ["format"] = Enum("Date format.", "dayMonthFullYear", "dayMonthShortYear", "dayMonth", "weekdayDayMonth"),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
            }, Array.Empty<string>(),
            a => ScenePresets.Date(ParseDate(Str(a, "format", "dayMonthFullYear")!), Str(a, "color", "#FFFFFF")!));

        AddQuick(reg, "show_solid_color", "Fill the whole strip with one color.",
            new JsonObject { ["color"] = Prop("string", "#RRGGBB." + ColorNote) }, new[] { "color" },
            a => ScenePresets.SolidColor(ReqStr(a, "color")));

        AddQuick(reg, "show_blank", "Switch every LED off.", new JsonObject(), Array.Empty<string>(), _ => ScenePresets.Blank());

        AddQuick(reg, "show_scrolling_text", "Scroll text across the strip (moved by the app about once a second).",
            new JsonObject
            {
                ["text"] = Prop("string", "The text."),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
                ["speed"] = Prop("number", "Pixels per second (default 10)."),
            }, new[] { "text" },
            a => Full("scroll", new ScrollingTextSettings
            {
                Content = ReqStr(a, "text"), Color = Str(a, "color", "#FFFFFF")!, Speed = Dbl(a, "speed") ?? 10.0, Uppercase = true,
            }));

        AddQuick(reg, "show_icon", "Show a built-in icon in the middle of the strip.",
            new JsonObject
            {
                ["icon"] = Enum("Which icon.", "blossom", "cpu", "gpu", "thermometer", "fan", "memory", "heart"),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
            }, new[] { "icon" },
            a => Full("icon", new BuiltInIconSettings { Icon = ParseIcon(ReqStr(a, "icon")), Color = Str(a, "color", "#F7B7D2")! }));

        AddQuick(reg, "show_metric", "Show one system sensor as text (e.g. \"CPU 42%\"), updated live.",
            new JsonObject
            {
                ["metric"] = Enum("Which sensor.", "cpuLoad", "cpuTemp", "gpuLoad", "gpuTemp", "memoryUsed", "fanRpm"),
                ["label"] = Prop("string", "Prefix; omit for the default, \"\" for none."),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
            }, new[] { "metric" },
            a => Full("metric", new SystemMetricSettings
            {
                Metric = ParseMetric(ReqStr(a, "metric")),
                Label = TryStr(a, "label"),
                Color = Str(a, "color", "#FFFFFF")!,
            }));

        AddQuick(reg, "show_metric_bar", "Show one system sensor as a bar across the strip, updated live.",
            new JsonObject
            {
                ["metric"] = Enum("Which sensor.", "cpuLoad", "cpuTemp", "gpuLoad", "gpuTemp", "memoryUsed", "fanRpm"),
                ["color"] = Prop("string", "#RRGGBB." + ColorNote),
            }, new[] { "metric" },
            a => Full("bar", new MetricBarSettings { Metric = ParseMetric(ReqStr(a, "metric")), Color = Str(a, "color", "#F2A3C3")! }));

        // ---- scenes and the app -------------------------------------------------------------

        Add(reg, "list_scenes",
            "Everything the user can pick in the app (built-ins such as 櫻花動畫 and 櫻花動畫・背景關燈, and their 我的畫面), " +
            "plus unsaved designs in this session.",
            Obj(),
            _ =>
            {
                var sb = new StringBuilder();
                foreach (var e in Entries())
                    sb.AppendLine($"- {e.Title} ({e.Kind.ToString().ToLowerInvariant()}{(_library.Contains(e.Path) ? ", 我的畫面" : "")}): {e.Subtitle}");
                if (_drafts.Count > 0) sb.AppendLine("Unsaved designs (show_animation to save): " + string.Join(", ", _drafts.Keys));
                return Task.FromResult<ToolOutput>(sb.ToString().TrimEnd());
            });

        Add(reg, "show_scene", "Put any scene from list_scenes on the strip, by its name.",
            Obj(new JsonObject { ["name"] = Prop("string", "The scene's name as list_scenes shows it.") }, "name"),
            async args =>
            {
                string name = ReqStr(args, "name");
                var e = FindEntry(name) ?? throw new ArgumentException($"no scene called \"{name}\"; see list_scenes.");
                await _app.SendAsync(new JsonObject
                {
                    ["op"] = "show", ["kind"] = e.Kind.ToString().ToLowerInvariant(), ["path"] = e.Path, ["by"] = "ai",
                }).ConfigureAwait(false);
                return $"Showing \"{e.Title}\".";
            });

        Add(reg, "get_status",
            "What the strip is showing, whether it is connected, the master brightness, whether AI control is allowed, " +
            "and the current widget profile when one is showing.",
            Obj(),
            async _ =>
            {
                var status = await _app.TryAskAsync(new JsonObject { ["op"] = "status" }).ConfigureAwait(false);
                if (status is null)
                    return $"{AppInfo.Name} is not running. It starts by itself when something is shown" +
                           (_app.AiAllowed ? "." : $", once AI control is allowed. {AppLink.NotAllowed}");
                return status.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            });

        Add(reg, "set_brightness", "Set the strip's master brightness, 1–100 %.",
            Obj(new JsonObject { ["percent"] = Prop("integer", "1–100.") }, "percent"),
            async args =>
            {
                int pct = Int(args, "percent") is int p && p is >= 1 and <= 100 ? p : throw new ArgumentException("'percent' must be 1–100.");
                await _app.SendAsync(new JsonObject { ["op"] = "brightness", ["percent"] = pct, ["by"] = "ai" }).ConfigureAwait(false);
                return $"Brightness set to {pct}%.";
            });

        Add(reg, "get_metrics",
            "Current sensor readings (CPU/GPU load and temperature, memory %, fan rpm). null = unavailable " +
            "(temperatures and fans usually need the app to run as administrator).",
            Obj(),
            _ =>
            {
                var m = Metrics().Sample();
                var o = new JsonObject
                {
                    ["cpuLoadPercent"] = m.CpuLoadPercent, ["cpuTempC"] = m.CpuTempC,
                    ["gpuLoadPercent"] = m.GpuLoadPercent, ["gpuTempC"] = m.GpuTempC,
                    ["memoryUsedPercent"] = m.MemoryUsedPercent, ["fanRpm"] = m.FanRpm,
                };
                return Task.FromResult<ToolOutput>(o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            });

        return reg;
    }

    // ---- designs ---------------------------------------------------------------------

    /// <summary>A design by name: being worked on here, in 我的畫面, or a built-in animation.</summary>
    private PixelAnimation Load(string name)
    {
        if (_drafts.TryGetValue(name, out var draft)) return draft;
        var e = FindEntry(name);
        if (e is { Kind: SceneKind.Animation, Path: { } path })
        {
            var a = PixelAnimation.FromFileJson(File.ReadAllText(path));
            if (_library.Contains(path)) _drafts[name] = a;      // keep editing the user's own copy
            return a;
        }
        if (e is not null)
            throw new ArgumentException($"\"{name}\" is a {e.Kind.ToString().ToLowerInvariant()} scene, not a pixel animation.");
        throw new ArgumentException($"no design called \"{name}\": start one with create_animation, or see list_scenes.");
    }

    private IReadOnlyList<SceneEntry> Entries() => SceneCatalog.AllEntries(_library, _animationsFolder);

    private SceneEntry? FindEntry(string name)
        => Entries().FirstOrDefault(e => string.Equals(e.Title, name, StringComparison.OrdinalIgnoreCase))
           ?? Entries().FirstOrDefault(e => e.Path is not null
                && string.Equals(Path.GetFileNameWithoutExtension(e.Path), name, StringComparison.OrdinalIgnoreCase));

    private static string Summary(PixelAnimation a)
    {
        double seconds = a.Steps / a.Fps;
        int lit = a.Frames.Sum(f => f.Cells.Count(p => p.On && !p.Output.Equals(Rgb.Black)));
        return string.Create(CultureInfo.InvariantCulture,
            $"{a.Frames.Count} frame(s), {a.Steps} step(s) at {a.Fps:0.##} fps = {seconds:0.#} s per loop; {lit} lit pixel(s) in total.");
    }

    private static string Notes(PixelAnimation a)
    {
        var notes = a.Diagnose();
        return notes.Count == 0 ? "" : "\nNote: " + string.Join("\nNote: ", notes);
    }

    private static List<int> Spread(int count, int max)
    {
        if (count <= max) return Enumerable.Range(0, count).ToList();
        return Enumerable.Range(0, max).Select(i => (int)Math.Round(i * (count - 1) / (double)(max - 1))).Distinct().ToList();
    }

    private static List<int> SelectFrames(PixelAnimation a, JsonNode? selector, bool defaultAllWhenSingle, bool defaultAll = false)
    {
        int n = a.Frames.Count;
        int Check(int i) => i >= 0 && i < n ? i : throw new ArgumentException($"frame {i} does not exist; frames are 0–{n - 1}.");
        switch (selector)
        {
            case null when defaultAll || (defaultAllWhenSingle && n == 1):
                return Enumerable.Range(0, n).ToList();
            case null:
                throw new ArgumentException($"say which frames ('frames': a number, a list or \"all\"); this design has {n}.");
            case JsonValue v when v.TryGetValue<string>(out var s) && s == "all":
                return Enumerable.Range(0, n).ToList();
            case JsonValue v when v.TryGetValue<int>(out var i):
                return new List<int> { Check(i) };
            case JsonArray arr:
                return arr.Select(x => (x as JsonValue)?.TryGetValue<int>(out var i) == true ? Check(i)
                    : throw new ArgumentException("'frames' list must contain frame numbers.")).Distinct().ToList();
            default:
                throw new ArgumentException("'frames' must be a frame number, a list of them, or \"all\".");
        }
    }

    private static List<PixelEdit> ParseEdits(JsonNode? node)
    {
        if (node is not JsonArray arr || arr.Count == 0) throw new ArgumentException("'pixels' must be a non-empty list of changes.");
        var edits = new List<PixelEdit>(arr.Count);
        for (int i = 0; i < arr.Count; i++)
        {
            if (arr[i] is not JsonObject o) throw new ArgumentException($"pixels[{i}] must be an object.");
            int Coord(string key) => Int(o, key) ?? throw new ArgumentException($"pixels[{i}] needs '{key}'.");
            Rgb? color = null;
            if (TryStr(o, "color") is { } c)
            {
                try { color = Rgb.FromHex(c); }
                catch { throw new ArgumentException($"pixels[{i}].color \"{c}\" must be #RRGGBB."); }
            }
            edits.Add(new PixelEdit
            {
                X = Coord("x"), Y = Coord("y"), X2 = Int(o, "x2"), Y2 = Int(o, "y2"),
                Color = color, Brightness = Int(o, "brightness"),
                On = o["on"] is JsonValue ov && ov.TryGetValue<bool>(out var on) ? on : null,
            });
        }
        return edits;
    }

    private async Task ShowProfileAsync(ProfileConfigV2 profile, string title)
        => await _app.SendAsync(new JsonObject
        {
            ["op"] = "showProfile", ["profile"] = JsonNode.Parse(ProfileSerializer.Serialize(profile)), ["title"] = title, ["by"] = "ai",
        }).ConfigureAwait(false);

    private void AddQuick(ToolRegistry reg, string name, string description, JsonObject props, string[] required,
        Func<JsonObject, ProfileConfigV2> build)
        => Add(reg, name, description + " Not saved; for a design to keep, use show_design with a name.",
            Obj(props, required),
            async args =>
            {
                var profile = build(args);
                profile.Validate();
                await ShowProfileAsync(profile, name.Replace("show_", "").Replace('_', ' ')).ConfigureAwait(false);
                return "Done: showing it on the strip.";
            });

    private static ProfileConfigV2 ParseProfile(JsonObject args)
    {
        string json = args["profile"] switch
        {
            JsonObject o => o.ToJsonString(),
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            null => throw new ArgumentException("'profile' is required."),
            var other => other.ToJsonString(),
        };
        var profile = ProfileSerializer.Deserialize(json);
        profile.Validate();
        return profile;
    }

    private static ProfileConfigV2 Full(string id, WidgetSettings settings) => new()
    {
        Regions = new[]
        {
            new RegionConfig
            {
                Id = id, X = 0, Y = 0, Width = Matrix900.MatrixWidth, Height = Matrix900.MatrixHeight,
                Widget = new WidgetConfig(settings),
            },
        },
    };

    private ISystemMetricsProvider Metrics() => _metrics ??= SafeMetrics();

    private ISystemMetricsProvider SafeMetrics()
    {
        try { return _createMetrics(); }
        catch { return NullSystemMetricsProvider.Instance; }
    }

    // ---- schema helpers ---------------------------------------------------------------

    private static void Add(ToolRegistry reg, string name, string description, JsonObject schema, Func<JsonObject, Task<ToolOutput>> handler)
        => reg.Add(new ToolDefinition { Name = name, Description = description, InputSchema = schema, Handler = handler });

    private static JsonObject Obj(JsonObject? props = null, params string[] required)
    {
        var o = new JsonObject { ["type"] = "object", ["properties"] = props ?? new JsonObject() };
        if (required.Length > 0) o["required"] = new JsonArray(required.Select(r => (JsonNode)r!).ToArray());
        return o;
    }

    private static JsonObject Prop(string type, string description) => new() { ["type"] = type, ["description"] = description };

    private static JsonObject Enum(string description, params string[] values) => new()
    {
        ["type"] = "string", ["description"] = description, ["enum"] = new JsonArray(values.Select(v => (JsonNode)v!).ToArray()),
    };

    private static JsonObject PaletteSchema() => new()
    {
        ["type"] = "object",
        ["description"] = "Key (one character, not \".\") → \"#RRGGBB\" or \"#RRGGBB@NN\" (NN = brightness %). \".\" in a row is an LED that is off.",
        ["additionalProperties"] = new JsonObject { ["type"] = "string" },
    };

    private static JsonObject FramesSchema() => new()
    {
        ["type"] = "array",
        ["description"] = "Frames: {\"rows\": [10 strings of 90 characters], \"hold\": steps (optional)} or just the 10 rows.",
        ["items"] = new JsonObject(),
    };

    private static JsonObject FrameSelector(string description) => new() { ["description"] = description };

    private static JsonObject ProfileSchema() => new()
    {
        ["type"] = "object",
        ["description"] = "A schema-v2 profile: {\"schema\":2, \"canvas\":{...}, \"regions\":[{\"id\",\"x\",\"y\",\"width\",\"height\",\"widget\":{\"type\":…}}]}. " +
                          "Widgets: staticText, clock, date, scrollingText, systemMetric, metricBar, builtInIcon, blank.",
    };

    private static bool TryVal<T>(JsonObject a, string key, out T value)
    {
        value = default!;
        return a[key] is JsonValue v && v.TryGetValue(out value!);
    }

    private static string? TryStr(JsonObject a, string key) => TryVal<string>(a, key, out var s) ? s : null;
    private static string? Str(JsonObject a, string key, string? def) => TryStr(a, key) ?? def;
    private static string ReqStr(JsonObject a, string key)
        => TryStr(a, key) is { Length: > 0 } s ? s : throw new ArgumentException($"'{key}' is required.");
    private static bool Bool(JsonObject a, string key, bool def) => TryVal<bool>(a, key, out var b) ? b : def;
    private static int? Int(JsonObject a, string key)
    {
        if (TryVal<int>(a, key, out var i)) return i;
        if (TryVal<double>(a, key, out var d) && d == Math.Floor(d)) return (int)d;
        return null;
    }
    private static double? Dbl(JsonObject a, string key) => TryVal<double>(a, key, out var d) ? d : null;

    private static DateFormat ParseDate(string v) => v switch
    {
        "dayMonthFullYear" => DateFormat.DayMonthFullYear,
        "dayMonthShortYear" => DateFormat.DayMonthShortYear,
        "dayMonth" => DateFormat.DayMonth,
        "weekdayDayMonth" => DateFormat.WeekdayDayMonth,
        _ => throw new ArgumentException($"unknown date format '{v}'."),
    };

    private static HorizontalAlignment ParseAlign(string v) => v switch
    {
        "start" => HorizontalAlignment.Start,
        "center" => HorizontalAlignment.Center,
        "end" => HorizontalAlignment.End,
        _ => throw new ArgumentException($"unknown align '{v}'."),
    };

    private static MetricKind ParseMetric(string v) => v switch
    {
        "cpuLoad" => MetricKind.CpuLoad,
        "cpuTemp" => MetricKind.CpuTemp,
        "gpuLoad" => MetricKind.GpuLoad,
        "gpuTemp" => MetricKind.GpuTemp,
        "memoryUsed" => MetricKind.MemoryUsed,
        "fanRpm" => MetricKind.FanRpm,
        _ => throw new ArgumentException($"unknown metric '{v}'."),
    };

    private static IconGlyph ParseIcon(string v) => v switch
    {
        "blossom" => IconGlyph.Blossom,
        "cpu" => IconGlyph.Cpu,
        "gpu" => IconGlyph.Gpu,
        "thermometer" => IconGlyph.Thermometer,
        "fan" => IconGlyph.Fan,
        "memory" => IconGlyph.Memory,
        "heart" => IconGlyph.Heart,
        _ => throw new ArgumentException($"unknown icon '{v}'."),
    };
}
