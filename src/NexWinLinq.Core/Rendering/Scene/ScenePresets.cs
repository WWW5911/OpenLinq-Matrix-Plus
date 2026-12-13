using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Rendering.Scene;

/// <summary>Convenience builders for common single-purpose scene profiles.</summary>
public static class ScenePresets
{
    private static RegionConfig FullCanvas(string id, WidgetSettings settings, string? background = null) => new()
    {
        Id = id, X = 0, Y = 0, Width = Matrix900.MatrixWidth, Height = Matrix900.MatrixHeight,
        BackgroundColor = background, Widget = new WidgetConfig(settings),
    };

    public static ProfileConfigV2 SolidColor(string hex) => new()
    {
        Canvas = new CanvasConfig { BackgroundColor = hex },
        Regions = Array.Empty<RegionConfig>(),
    };

    public static ProfileConfigV2 Blank() => SolidColor("#000000");

    public static ProfileConfigV2 Text(string content, string color = "#FFFFFF",
        HorizontalAlignment align = HorizontalAlignment.Center) => new()
    {
        Regions = new[]
        {
            FullCanvas("text", new StaticTextSettings
            {
                Content = string.IsNullOrEmpty(content) ? " " : content,
                Color = color,
                HorizontalAlignment = align,
                Uppercase = true,
                Overflow = TextOverflow.Truncate,
            }),
        },
    };

    public static ProfileConfigV2 Clock(bool rainbow = false, string color = "#FFFFFF", bool showSeconds = false) => new()
    {
        Effect = rainbow ? new ForegroundRainbowEffect { Speed = 0.15 } : new NoDisplayEffect(),
        Regions = new[]
        {
            FullCanvas("clock", new ClockSettings
            {
                Format = ClockFormat.Hour24,
                ShowSeconds = showSeconds,
                Color = color,
            }),
        },
    };

    public static ProfileConfigV2 Date(DateFormat format = DateFormat.DayMonthFullYear, string color = "#FFFFFF") => new()
    {
        Regions = new[]
        {
            FullCanvas("date", new DateSettings { Format = format, Color = color, Overflow = TextOverflow.Truncate }),
        },
    };
}
