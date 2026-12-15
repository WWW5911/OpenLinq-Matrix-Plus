using System.Text.Json.Nodes;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.Mcp;

/// <summary>Builds the MCP tool set that drives a <see cref="DisplayController"/>.</summary>
public static class DisplayTools
{
    /// <summary>
    /// Black and "off" are different things on an LED strip, and a designer must know it:
    /// a dark color that reads as black on a monitor still lights the LED.
    /// </summary>
    public const string LedColorRule =
        "LED colors: #000000 is the only value that switches an LED OFF (no light). Any other color, " +
        "however dark, lights the LED: a near-black such as #0A0514 shows as a faint glow on the strip, " +
        "not as black. So use exactly #000000 for an unlit background or gaps, and a dim color only when " +
        "a faint glow is intended. Dark values are far more visible on LEDs than on a monitor.";

    private const string ColorNote = " #000000 = LED off; any other color, even near-black, glows.";

    public static ToolRegistry Build(DisplayController display)
    {
        var reg = new ToolRegistry();

        reg.Add(new ToolDefinition
        {
            Name = "get_status",
            Description = "Report whether the Matrix900 is connected, the active scene, brightness and upload counters.",
            InputSchema = Obj(),
            Handler = _ => Task.FromResult(StatusText(display)),
        });

        reg.Add(new ToolDefinition
        {
            Name = "get_profile",
            Description = "Return the profile currently driving the panel as schema-v2 JSON (ready to save or edit and re-apply).",
            InputSchema = Obj(),
            Handler = _ => Task.FromResult(ProfileSerializer.Serialize(display.CurrentProfile)),
        });

        reg.Add(new ToolDefinition
        {
            Name = "set_brightness",
            Description = "Set panel brightness as a percentage (1-100).",
            InputSchema = Obj(
                props: new JsonObject { ["percent"] = Prop("integer", "Brightness 1-100.") },
                required: new[] { "percent" }),
            Handler = args =>
            {
                int pct = ReqInt(args, "percent");
                display.SetBrightness(pct);
                return Task.FromResult($"Brightness set to {pct}%.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_clock",
            Description = "Show a clock filling the panel.",
            InputSchema = Obj(props: new JsonObject
            {
                ["format"] = Enum("Clock format.", "hour24", "hour12"),
                ["showSeconds"] = Prop("boolean", "Include seconds."),
                ["color"] = Prop("string", "Text color as #RRGGBB." + ColorNote),
            }),
            Handler = args =>
            {
                var fmt = Str(args, "format", "hour24") == "hour12" ? ClockFormat.Hour12 : ClockFormat.Hour24;
                display.ShowClock(fmt, Bool(args, "showSeconds", false), Str(args, "color", "#FFFFFF"));
                return Task.FromResult("Showing clock.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_date",
            Description = "Show the date filling the panel.",
            InputSchema = Obj(props: new JsonObject
            {
                ["format"] = Enum("Date format.", "dayMonthFullYear", "dayMonthShortYear", "dayMonth", "weekdayDayMonth"),
                ["color"] = Prop("string", "Text color as #RRGGBB." + ColorNote),
            }),
            Handler = args =>
            {
                var fmt = ParseDate(Str(args, "format", "dayMonthFullYear"));
                display.ShowDate(fmt, Str(args, "color", "#FFFFFF"));
                return Task.FromResult("Showing date.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_text",
            Description = "Show static text filling the panel (90x10; keep it short).",
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["text"] = Prop("string", "The text to display."),
                    ["color"] = Prop("string", "Text color as #RRGGBB." + ColorNote),
                    ["align"] = Enum("Horizontal alignment.", "center", "start", "end"),
                },
                required: new[] { "text" }),
            Handler = args =>
            {
                display.ShowText(ReqStr(args, "text"), Str(args, "color", "#FFFFFF"), ParseAlign(Str(args, "align", "center")));
                return Task.FromResult("Showing text.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_solid_color",
            Description = "Fill the whole panel with one solid color.",
            InputSchema = Obj(
                props: new JsonObject { ["color"] = Prop("string", "Fill color as #RRGGBB." + ColorNote) },
                required: new[] { "color" }),
            Handler = args =>
            {
                display.ShowSolidColor(ReqStr(args, "color"));
                return Task.FromResult("Showing solid color.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_blank",
            Description = "Blank the panel (all pixels off).",
            InputSchema = Obj(),
            Handler = _ => { display.ShowBlank(); return Task.FromResult("Panel blanked."); },
        });

        reg.Add(new ToolDefinition
        {
            Name = "set_rainbow",
            Description = "Toggle the experimental host-pushed rainbow effect over foreground pixels. "
                        + "Updates slowly (~1 fps) and may increase hardware wear; off by default.",
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["enabled"] = Prop("boolean", "Turn the rainbow on or off."),
                    ["speed"] = Prop("number", "Cycles per second, 0-2 (optional)."),
                },
                required: new[] { "enabled" }),
            Handler = args =>
            {
                display.SetRainbow(ReqBool(args, "enabled"), Dbl(args, "speed"));
                return Task.FromResult($"Rainbow {(display.RainbowEnabled ? "enabled" : "disabled")}.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "get_metrics",
            Description = "Read current system sensors (CPU/GPU load & temperature, memory %, fan rpm). "
                        + "A null value means the sensor is unavailable (temperatures/fan usually need elevation).",
            InputSchema = Obj(),
            Handler = _ =>
            {
                var m = display.SampleMetrics();
                var o = new JsonObject
                {
                    ["cpuLoadPercent"] = m.CpuLoadPercent,
                    ["cpuTempC"] = m.CpuTempC,
                    ["gpuLoadPercent"] = m.GpuLoadPercent,
                    ["gpuTempC"] = m.GpuTempC,
                    ["memoryUsedPercent"] = m.MemoryUsedPercent,
                    ["fanRpm"] = m.FanRpm,
                };
                return Task.FromResult(o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_metric",
            Description = "Show a single system metric as text filling the panel (e.g. \"CPU 42%\").",
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["metric"] = Enum("Which metric.", "cpuLoad", "cpuTemp", "gpuLoad", "gpuTemp", "memoryUsed", "fanRpm"),
                    ["label"] = Prop("string", "Prefix label; omit for the metric default, \"\" for none."),
                    ["color"] = Prop("string", "Text color as #RRGGBB." + ColorNote),
                },
                required: new[] { "metric" }),
            Handler = args =>
            {
                string? label = TryVal<string>(args, "label", out var l) ? l : null;
                display.ShowMetric(ParseMetric(ReqStr(args, "metric")), label, Str(args, "color", "#FFFFFF"));
                return Task.FromResult("Showing metric.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_metric_bar",
            Description = "Show a system metric as a horizontal bar filling the panel.",
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["metric"] = Enum("Which metric.", "cpuLoad", "cpuTemp", "gpuLoad", "gpuTemp", "memoryUsed", "fanRpm"),
                    ["color"] = Prop("string", "Bar color as #RRGGBB." + ColorNote),
                },
                required: new[] { "metric" }),
            Handler = args =>
            {
                display.ShowMetricBar(ParseMetric(ReqStr(args, "metric")), Str(args, "color", "#F2A3C3"));
                return Task.FromResult("Showing metric bar.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_scrolling_text",
            Description = "Scroll text across the panel. Host-animated (~1 fps); for a marquee this means steady "
                        + "USB traffic, so prefer short runs.",
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["text"] = Prop("string", "The text to scroll."),
                    ["color"] = Prop("string", "Text color as #RRGGBB." + ColorNote),
                    ["speed"] = Prop("number", "Pixels per second (default 10)."),
                },
                required: new[] { "text" }),
            Handler = args =>
            {
                display.ShowScrollingText(ReqStr(args, "text"), Str(args, "color", "#FFFFFF"), Dbl(args, "speed") ?? 10.0);
                return Task.FromResult("Scrolling text.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "show_icon",
            Description = "Show a built-in icon centered on the panel.",
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["icon"] = Enum("Which icon.", "blossom", "cpu", "gpu", "thermometer", "fan", "memory", "heart"),
                    ["color"] = Prop("string", "Icon color as #RRGGBB." + ColorNote),
                },
                required: new[] { "icon" }),
            Handler = args =>
            {
                display.ShowIcon(ParseIcon(ReqStr(args, "icon")), Str(args, "color", "#F7B7D2"));
                return Task.FromResult("Showing icon.");
            },
        });

        reg.Add(new ToolDefinition
        {
            Name = "apply_profile",
            Description = "Apply a complete custom layout to the panel: a schema-v2 profile object with canvas, "
                        + "regions (each with x/y/width/height and a widget) and an optional effect. "
                        + "Use get_profile to see the exact shape. " + LedColorRule,
            InputSchema = Obj(
                props: new JsonObject
                {
                    ["profile"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["description"] = "A schema-v2 profile object (or a JSON string of one).",
                    },
                    ["name"] = Prop("string", "A label for the scene (optional)."),
                },
                required: new[] { "profile" }),
            Handler = args =>
            {
                string json = args["profile"] switch
                {
                    JsonObject o => o.ToJsonString(),
                    JsonValue v when v.TryGetValue<string>(out var s) => s,
                    null => throw new ArgumentException("'profile' is required."),
                    var other => other.ToJsonString(),
                };
                var profile = ProfileSerializer.Deserialize(json);
                display.ApplyProfile(profile, Str(args, "name", "Custom"));
                return Task.FromResult($"Applied profile '{display.SceneName}' with {profile.Regions.Count} region(s).");
            },
        });

        return reg;
    }

    // ---- status -----------------------------------------------------------

    private static string StatusText(DisplayController display)
    {
        var s = display.Status;
        var status = new JsonObject
        {
            ["connected"] = s.DeviceAvailable,
            ["devicePath"] = s.DevicePath,
            ["scene"] = display.SceneName,
            ["rainbow"] = display.RainbowEnabled,
            ["requestedBrightness"] = display.RequestedBrightness,
            ["uploads"] = s.SuccessfulUploads,
            ["duplicatesSkipped"] = s.DuplicateFramesSkipped,
            ["failures"] = s.FrameTransactionsFailed,
            ["pendingCommands"] = s.PendingCommands,
            ["lastError"] = s.LastDisplayError,
        };
        return status.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }

    // ---- schema + arg helpers --------------------------------------------

    private static JsonObject Obj(JsonObject? props = null, string[]? required = null)
    {
        var o = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = props ?? new JsonObject(),
        };
        if (required is { Length: > 0 })
        {
            var arr = new JsonArray();
            foreach (var r in required) arr.Add(r);
            o["required"] = arr;
        }
        return o;
    }

    private static JsonObject Prop(string type, string description) => new()
    {
        ["type"] = type,
        ["description"] = description,
    };

    private static JsonObject Enum(string description, params string[] values)
    {
        var arr = new JsonArray();
        foreach (var v in values) arr.Add(v);
        return new JsonObject { ["type"] = "string", ["description"] = description, ["enum"] = arr, ["default"] = values[0] };
    }

    private static bool TryVal<T>(JsonObject a, string key, out T value)
    {
        value = default!;
        return a[key] is JsonValue v && v.TryGetValue(out value!);
    }

    private static string Str(JsonObject a, string key, string def)
        => TryVal<string>(a, key, out var s) ? s : def;

    private static string ReqStr(JsonObject a, string key)
        => TryVal<string>(a, key, out var s) && !string.IsNullOrEmpty(s)
            ? s : throw new ArgumentException($"'{key}' is required.");

    private static bool Bool(JsonObject a, string key, bool def)
        => TryVal<bool>(a, key, out var b) ? b : def;

    private static bool ReqBool(JsonObject a, string key)
        => TryVal<bool>(a, key, out var b) ? b : throw new ArgumentException($"'{key}' is required.");

    private static int ReqInt(JsonObject a, string key)
        => TryVal<int>(a, key, out var i) ? i
            : throw new ArgumentException($"'{key}' is required and must be an integer.");

    private static double? Dbl(JsonObject a, string key)
        => TryVal<double>(a, key, out var d) ? d : null;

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
