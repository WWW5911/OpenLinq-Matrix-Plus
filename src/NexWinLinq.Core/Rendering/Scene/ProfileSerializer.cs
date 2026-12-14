using System.Text.Json;
using System.Text.Json.Nodes;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Fonts;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Rendering.Scene;

/// <summary>
/// Reads and writes <see cref="ProfileConfigV2"/> as schema-v2 JSON, the profile
/// interchange format shared with NexTuxLinq. The JSON is stable and human-
/// readable so profiles author on Linux import on Windows and vice versa.
///
/// Polymorphic members (widget settings, display effect) carry a <c>"type"</c>
/// discriminator; every enum is a lowerCamelCase string. Unknown members are
/// rejected with a precise message rather than silently dropped.
/// </summary>
public static class ProfileSerializer
{
    public const int SchemaVersion = 2;

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
    };

    public sealed class ProfileFormatException : Exception
    {
        public ProfileFormatException(string message) : base(message) { }
    }

    // ---- serialize --------------------------------------------------------

    public static string Serialize(ProfileConfigV2 profile)
    {
        var root = new JsonObject
        {
            ["schema"] = SchemaVersion,
        };
        if (profile.Brightness is { } b) root["brightness"] = b;
        root["canvas"] = new JsonObject
        {
            ["width"] = profile.Canvas.Width,
            ["height"] = profile.Canvas.Height,
            ["backgroundColor"] = profile.Canvas.BackgroundColor,
        };
        root["effect"] = WriteEffect(profile.Effect);

        var regions = new JsonArray();
        foreach (var r in profile.Regions) regions.Add(WriteRegion(r));
        root["regions"] = regions;

        return root.ToJsonString(WriteOptions);
    }

    private static JsonObject WriteEffect(DisplayEffect effect) => effect switch
    {
        NoDisplayEffect => new JsonObject { ["type"] = "none" },
        ForegroundRainbowEffect r => new JsonObject
        {
            ["type"] = "foregroundRainbow",
            ["direction"] = r.Direction == RainbowDirection.RearToFront ? "rearToFront" : "frontToRear",
            ["speed"] = r.Speed,
        },
        _ => throw new ProfileFormatException($"cannot serialize effect '{effect.GetType().Name}'."),
    };

    private static JsonObject WriteRegion(RegionConfig r)
    {
        var o = new JsonObject
        {
            ["id"] = r.Id,
            ["x"] = r.X,
            ["y"] = r.Y,
            ["width"] = r.Width,
            ["height"] = r.Height,
            ["enabled"] = r.Enabled,
            ["widget"] = WriteWidget(r.Widget.Settings),
        };
        if (r.Name is not null) o["name"] = r.Name;
        if (r.BackgroundColor is not null) o["backgroundColor"] = r.BackgroundColor;
        return o;
    }

    private static JsonObject WriteWidget(WidgetSettings s)
    {
        switch (s)
        {
            case BlankSettings:
                return new JsonObject { ["type"] = "blank" };
            case StaticTextSettings t:
                return new JsonObject
                {
                    ["type"] = "staticText",
                    ["content"] = t.Content,
                    ["color"] = t.Color,
                    ["horizontalAlignment"] = HAlign(t.HorizontalAlignment),
                    ["verticalAlignment"] = VAlign(t.VerticalAlignment),
                    ["font"] = t.Font.Value(),
                    ["uppercase"] = t.Uppercase,
                    ["overflow"] = Overflow(t.Overflow),
                };
            case ClockSettings c:
                return new JsonObject
                {
                    ["type"] = "clock",
                    ["format"] = c.Format == ClockFormat.Hour24 ? "hour24" : "hour12",
                    ["showSeconds"] = c.ShowSeconds,
                    ["blinkSeparator"] = c.BlinkSeparator,
                    ["timeZone"] = c.TimeZone,
                    ["color"] = c.Color,
                    ["horizontalAlignment"] = HAlign(c.HorizontalAlignment),
                    ["verticalAlignment"] = VAlign(c.VerticalAlignment),
                    ["font"] = c.Font.Value(),
                };
            case DateSettings d:
                return new JsonObject
                {
                    ["type"] = "date",
                    ["format"] = DateFmt(d.Format),
                    ["weekdayLanguage"] = d.WeekdayLanguage == WeekdayLanguage.German ? "german" : "english",
                    ["timeZone"] = d.TimeZone,
                    ["color"] = d.Color,
                    ["horizontalAlignment"] = HAlign(d.HorizontalAlignment),
                    ["verticalAlignment"] = VAlign(d.VerticalAlignment),
                    ["font"] = d.Font.Value(),
                    ["overflow"] = Overflow(d.Overflow),
                };
            case ScrollingTextSettings st:
                return new JsonObject
                {
                    ["type"] = "scrollingText",
                    ["content"] = st.Content,
                    ["color"] = st.Color,
                    ["font"] = st.Font.Value(),
                    ["verticalAlignment"] = VAlign(st.VerticalAlignment),
                    ["uppercase"] = st.Uppercase,
                    ["speed"] = st.Speed,
                    ["gap"] = st.Gap,
                };
            case SystemMetricSettings sm:
            {
                var o = new JsonObject
                {
                    ["type"] = "systemMetric",
                    ["metric"] = Metric(sm.Metric),
                    ["showUnit"] = sm.ShowUnit,
                    ["decimals"] = sm.Decimals,
                    ["color"] = sm.Color,
                    ["font"] = sm.Font.Value(),
                    ["horizontalAlignment"] = HAlign(sm.HorizontalAlignment),
                    ["verticalAlignment"] = VAlign(sm.VerticalAlignment),
                    ["overflow"] = Overflow(sm.Overflow),
                };
                if (sm.Label is not null) o["label"] = sm.Label;
                return o;
            }
            case MetricBarSettings mb:
            {
                var o = new JsonObject
                {
                    ["type"] = "metricBar",
                    ["metric"] = Metric(mb.Metric),
                    ["color"] = mb.Color,
                    ["trackColor"] = mb.TrackColor,
                    ["reversed"] = mb.Reversed,
                };
                if (mb.Min is double mn) o["min"] = mn;
                if (mb.Max is double mx) o["max"] = mx;
                return o;
            }
            case BuiltInIconSettings bi:
                return new JsonObject
                {
                    ["type"] = "builtInIcon",
                    ["icon"] = Icon(bi.Icon),
                    ["color"] = bi.Color,
                    ["horizontalAlignment"] = HAlign(bi.HorizontalAlignment),
                    ["verticalAlignment"] = VAlign(bi.VerticalAlignment),
                };
            default:
                throw new ProfileFormatException($"cannot serialize widget '{s.Type}'.");
        }
    }

    // ---- deserialize ------------------------------------------------------

    public static ProfileConfigV2 Deserialize(string json)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(json); }
        catch (JsonException ex) { throw new ProfileFormatException($"invalid JSON: {ex.Message}"); }
        if (node is not JsonObject root) throw new ProfileFormatException("profile must be a JSON object.");

        int schema = GetInt(root, "schema", required: false) ?? SchemaVersion;
        if (schema != SchemaVersion)
            throw new ProfileFormatException($"unsupported schema version {schema}; expected {SchemaVersion}.");

        int? brightness = GetInt(root, "brightness", required: false);

        var canvas = new CanvasConfig();
        if (root["canvas"] is JsonObject canvasObj)
        {
            canvas = new CanvasConfig
            {
                Width = GetInt(canvasObj, "width", required: false) ?? Matrix900.MatrixWidth,
                Height = GetInt(canvasObj, "height", required: false) ?? Matrix900.MatrixHeight,
                BackgroundColor = GetString(canvasObj, "backgroundColor", required: false) ?? "#000000",
            };
        }

        var effect = ReadEffect(root["effect"]);

        var regions = new List<RegionConfig>();
        if (root["regions"] is JsonArray arr)
        {
            int index = 0;
            foreach (var item in arr)
            {
                if (item is not JsonObject ro)
                    throw new ProfileFormatException($"regions[{index}] must be an object.");
                regions.Add(ReadRegion(ro, index));
                index++;
            }
        }

        var profile = new ProfileConfigV2
        {
            Brightness = brightness,
            Canvas = canvas,
            Effect = effect,
            Regions = regions,
        };
        try { profile.Validate(); }
        catch (Exception ex) { throw new ProfileFormatException(ex.Message); }
        return profile;
    }

    private static DisplayEffect ReadEffect(JsonNode? node)
    {
        if (node is null) return new NoDisplayEffect();
        if (node is not JsonObject o) throw new ProfileFormatException("effect must be an object.");
        string type = GetString(o, "type", required: true)!;
        return type switch
        {
            "none" => new NoDisplayEffect(),
            "foregroundRainbow" => new ForegroundRainbowEffect
            {
                Direction = GetString(o, "direction", required: false) == "frontToRear"
                    ? RainbowDirection.FrontToRear : RainbowDirection.RearToFront,
                Speed = GetDouble(o, "speed", required: false) ?? 0.10,
            },
            _ => throw new ProfileFormatException($"unknown effect type '{type}'."),
        };
    }

    private static RegionConfig ReadRegion(JsonObject o, int index)
    {
        string where = $"regions[{index}]";
        var widgetNode = o["widget"] as JsonObject
            ?? throw new ProfileFormatException($"{where}.widget is required and must be an object.");
        return new RegionConfig
        {
            Id = GetString(o, "id", required: true, where)!,
            Name = GetString(o, "name", required: false, where),
            X = GetInt(o, "x", required: true, where)!.Value,
            Y = GetInt(o, "y", required: true, where)!.Value,
            Width = GetInt(o, "width", required: true, where)!.Value,
            Height = GetInt(o, "height", required: true, where)!.Value,
            Enabled = GetBool(o, "enabled", required: false, where) ?? true,
            BackgroundColor = GetString(o, "backgroundColor", required: false, where),
            Widget = new WidgetConfig(ReadWidget(widgetNode, where)),
        };
    }

    private static WidgetSettings ReadWidget(JsonObject o, string where)
    {
        string type = GetString(o, "type", required: true, where)!;
        return type switch
        {
            "blank" => new BlankSettings(),
            "staticText" => new StaticTextSettings
            {
                Content = GetString(o, "content", required: false, where) ?? "TEXT",
                Color = GetString(o, "color", required: false, where) ?? "#FFFFFF",
                HorizontalAlignment = ParseHAlign(GetString(o, "horizontalAlignment", required: false, where)),
                VerticalAlignment = ParseVAlign(GetString(o, "verticalAlignment", required: false, where)),
                Font = ParseFont(GetString(o, "font", required: false, where)),
                Uppercase = GetBool(o, "uppercase", required: false, where) ?? false,
                Overflow = ParseOverflow(GetString(o, "overflow", required: false, where)),
            },
            "clock" => new ClockSettings
            {
                Format = GetString(o, "format", required: false, where) == "hour12" ? ClockFormat.Hour12 : ClockFormat.Hour24,
                ShowSeconds = GetBool(o, "showSeconds", required: false, where) ?? false,
                BlinkSeparator = GetBool(o, "blinkSeparator", required: false, where) ?? false,
                TimeZone = GetString(o, "timeZone", required: false, where) ?? "local",
                Color = GetString(o, "color", required: false, where) ?? "#FFFFFF",
                HorizontalAlignment = ParseHAlign(GetString(o, "horizontalAlignment", required: false, where)),
                VerticalAlignment = ParseVAlign(GetString(o, "verticalAlignment", required: false, where)),
                Font = ParseFont(GetString(o, "font", required: false, where)),
            },
            "date" => new DateSettings
            {
                Format = ParseDateFmt(GetString(o, "format", required: false, where)),
                // Absent in NexTuxLinq files and older saves, which always meant German.
                WeekdayLanguage = GetString(o, "weekdayLanguage", required: false, where) == "english"
                    ? WeekdayLanguage.English : WeekdayLanguage.German,
                TimeZone = GetString(o, "timeZone", required: false, where) ?? "local",
                Color = GetString(o, "color", required: false, where) ?? "#FFFFFF",
                HorizontalAlignment = ParseHAlign(GetString(o, "horizontalAlignment", required: false, where)),
                VerticalAlignment = ParseVAlign(GetString(o, "verticalAlignment", required: false, where)),
                Font = ParseFont(GetString(o, "font", required: false, where)),
                Overflow = ParseOverflow(GetString(o, "overflow", required: false, where)),
            },
            "scrollingText" => new ScrollingTextSettings
            {
                Content = GetString(o, "content", required: false, where) ?? "SCROLLING TEXT",
                Color = GetString(o, "color", required: false, where) ?? "#FFFFFF",
                Font = ParseFont(GetString(o, "font", required: false, where)),
                VerticalAlignment = ParseVAlign(GetString(o, "verticalAlignment", required: false, where)),
                Uppercase = GetBool(o, "uppercase", required: false, where) ?? false,
                Speed = GetDouble(o, "speed", required: false, where) ?? 10.0,
                Gap = GetInt(o, "gap", required: false, where) ?? 6,
            },
            "systemMetric" => new SystemMetricSettings
            {
                Metric = ParseMetric(GetString(o, "metric", required: false, where)),
                Label = GetString(o, "label", required: false, where),
                ShowUnit = GetBool(o, "showUnit", required: false, where) ?? true,
                Decimals = GetInt(o, "decimals", required: false, where) ?? 0,
                Color = GetString(o, "color", required: false, where) ?? "#FFFFFF",
                Font = ParseFont(GetString(o, "font", required: false, where)),
                HorizontalAlignment = ParseHAlign(GetString(o, "horizontalAlignment", required: false, where)),
                VerticalAlignment = ParseVAlign(GetString(o, "verticalAlignment", required: false, where)),
                Overflow = ParseOverflow(GetString(o, "overflow", required: false, where)),
            },
            "metricBar" => new MetricBarSettings
            {
                Metric = ParseMetric(GetString(o, "metric", required: false, where)),
                Min = GetDouble(o, "min", required: false, where),
                Max = GetDouble(o, "max", required: false, where),
                Color = GetString(o, "color", required: false, where) ?? "#F2A3C3",
                TrackColor = GetString(o, "trackColor", required: false, where) ?? "#2B1E2A",
                Reversed = GetBool(o, "reversed", required: false, where) ?? false,
            },
            "builtInIcon" => new BuiltInIconSettings
            {
                Icon = ParseIcon(GetString(o, "icon", required: false, where)),
                Color = GetString(o, "color", required: false, where) ?? "#F7B7D2",
                HorizontalAlignment = ParseHAlign(GetString(o, "horizontalAlignment", required: false, where)),
                VerticalAlignment = ParseVAlign(GetString(o, "verticalAlignment", required: false, where)),
            },
            _ => throw new ProfileFormatException($"{where}.widget: unknown or unsupported type '{type}'."),
        };
    }

    // ---- enum mapping -----------------------------------------------------

    private static string HAlign(HorizontalAlignment a) => a switch
    {
        HorizontalAlignment.Start => "start",
        HorizontalAlignment.Center => "center",
        HorizontalAlignment.End => "end",
        _ => "center",
    };

    private static HorizontalAlignment ParseHAlign(string? v) => v switch
    {
        null or "center" => HorizontalAlignment.Center,
        "start" => HorizontalAlignment.Start,
        "end" => HorizontalAlignment.End,
        _ => throw new ProfileFormatException($"unknown horizontalAlignment '{v}'."),
    };

    private static string VAlign(VerticalAlignment a) => a switch
    {
        VerticalAlignment.Top => "top",
        VerticalAlignment.Center => "center",
        VerticalAlignment.Bottom => "bottom",
        _ => "center",
    };

    private static VerticalAlignment ParseVAlign(string? v) => v switch
    {
        null or "center" => VerticalAlignment.Center,
        "top" => VerticalAlignment.Top,
        "bottom" => VerticalAlignment.Bottom,
        _ => throw new ProfileFormatException($"unknown verticalAlignment '{v}'."),
    };

    private static string Overflow(TextOverflow o) => o switch
    {
        TextOverflow.Error => "error",
        TextOverflow.Truncate => "truncate",
        TextOverflow.Clip => "clip",
        _ => "error",
    };

    private static TextOverflow ParseOverflow(string? v) => v switch
    {
        null or "error" => TextOverflow.Error,
        "truncate" => TextOverflow.Truncate,
        "clip" => TextOverflow.Clip,
        _ => throw new ProfileFormatException($"unknown overflow '{v}'."),
    };

    private static string DateFmt(DateFormat f) => f switch
    {
        DateFormat.DayMonthFullYear => "dayMonthFullYear",
        DateFormat.DayMonthShortYear => "dayMonthShortYear",
        DateFormat.DayMonth => "dayMonth",
        DateFormat.WeekdayDayMonth => "weekdayDayMonth",
        _ => "dayMonthFullYear",
    };

    private static DateFormat ParseDateFmt(string? v) => v switch
    {
        null or "dayMonthFullYear" => DateFormat.DayMonthFullYear,
        "dayMonthShortYear" => DateFormat.DayMonthShortYear,
        "dayMonth" => DateFormat.DayMonth,
        "weekdayDayMonth" => DateFormat.WeekdayDayMonth,
        _ => throw new ProfileFormatException($"unknown date format '{v}'."),
    };

    private static FontChoice ParseFont(string? v)
    {
        if (v is null) return FontChoice.Auto;
        try { return FontChoiceExtensions.ParseFontChoice(v); }
        catch (ArgumentException ex) { throw new ProfileFormatException(ex.Message); }
    }

    private static string Metric(MetricKind m) => m switch
    {
        MetricKind.CpuLoad => "cpuLoad",
        MetricKind.CpuTemp => "cpuTemp",
        MetricKind.GpuLoad => "gpuLoad",
        MetricKind.GpuTemp => "gpuTemp",
        MetricKind.MemoryUsed => "memoryUsed",
        MetricKind.FanRpm => "fanRpm",
        _ => "cpuLoad",
    };

    private static MetricKind ParseMetric(string? v) => v switch
    {
        null or "cpuLoad" => MetricKind.CpuLoad,
        "cpuTemp" => MetricKind.CpuTemp,
        "gpuLoad" => MetricKind.GpuLoad,
        "gpuTemp" => MetricKind.GpuTemp,
        "memoryUsed" => MetricKind.MemoryUsed,
        "fanRpm" => MetricKind.FanRpm,
        _ => throw new ProfileFormatException($"unknown metric '{v}'."),
    };

    private static string Icon(IconGlyph i) => i switch
    {
        IconGlyph.Cpu => "cpu",
        IconGlyph.Gpu => "gpu",
        IconGlyph.Thermometer => "thermometer",
        IconGlyph.Fan => "fan",
        IconGlyph.Memory => "memory",
        IconGlyph.Heart => "heart",
        IconGlyph.Blossom => "blossom",
        _ => "blossom",
    };

    private static IconGlyph ParseIcon(string? v) => v switch
    {
        null or "blossom" => IconGlyph.Blossom,
        "cpu" => IconGlyph.Cpu,
        "gpu" => IconGlyph.Gpu,
        "thermometer" => IconGlyph.Thermometer,
        "fan" => IconGlyph.Fan,
        "memory" => IconGlyph.Memory,
        "heart" => IconGlyph.Heart,
        _ => throw new ProfileFormatException($"unknown icon '{v}'."),
    };

    // ---- primitive readers ------------------------------------------------

    private static string? GetString(JsonObject o, string key, bool required, string? where = null)
    {
        if (!o.TryGetPropertyValue(key, out var n) || n is null)
            return required ? throw Missing(key, where) : null;
        if (n is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        throw new ProfileFormatException($"{Prefix(where)}'{key}' must be a string.");
    }

    private static int? GetInt(JsonObject o, string key, bool required, string? where = null)
    {
        if (!o.TryGetPropertyValue(key, out var n) || n is null)
            return required ? throw Missing(key, where) : null;
        if (n is JsonValue v && v.TryGetValue<int>(out var i)) return i;
        throw new ProfileFormatException($"{Prefix(where)}'{key}' must be an integer.");
    }

    private static double? GetDouble(JsonObject o, string key, bool required, string? where = null)
    {
        if (!o.TryGetPropertyValue(key, out var n) || n is null)
            return required ? throw Missing(key, where) : null;
        if (n is JsonValue v && v.TryGetValue<double>(out var d)) return d;
        throw new ProfileFormatException($"{Prefix(where)}'{key}' must be a number.");
    }

    private static bool? GetBool(JsonObject o, string key, bool required, string? where = null)
    {
        if (!o.TryGetPropertyValue(key, out var n) || n is null)
            return required ? throw Missing(key, where) : null;
        if (n is JsonValue v && v.TryGetValue<bool>(out var b)) return b;
        throw new ProfileFormatException($"{Prefix(where)}'{key}' must be a boolean.");
    }

    private static ProfileFormatException Missing(string key, string? where)
        => new($"{Prefix(where)}'{key}' is required.");

    private static string Prefix(string? where) => where is null ? "" : $"{where}.";
}
