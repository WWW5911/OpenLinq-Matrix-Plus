using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Fonts;

namespace NexWinLinq.Core.Rendering.Widgets;

/// <summary>A built-in monochrome icon glyph (see BuiltinIcons).</summary>
public enum IconGlyph { Cpu, Gpu, Thermometer, Fan, Memory, Heart, Blossom }

public enum WidgetType { Blank, Clock, StaticText, ScrollingText, Date, SystemMetric, MetricBar, BuiltInIcon }

public enum HorizontalAlignment { Start, Center, End }
public enum VerticalAlignment { Top, Center, Bottom }
public enum TextOverflow { Error, Truncate, Clip }
public enum ClockFormat { Hour12, Hour24 }
public enum DateFormat { DayMonthFullYear, DayMonthShortYear, DayMonth, WeekdayDayMonth }

/// <summary>Weekday abbreviations for <see cref="DateFormat.WeekdayDayMonth"/>: MON… or the original MO.…</summary>
public enum WeekdayLanguage { English, German }

/// <summary>Base type for strictly-typed widget settings. Port of WidgetSettings union.</summary>
public abstract record WidgetSettings
{
    public abstract WidgetType Type { get; }
}

public sealed record BlankSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.Blank;
}

public sealed record StaticTextSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.StaticText;
    public string Content { get; init; } = "TEXT";
    public string Color { get; init; } = "#FFFFFF";
    public HorizontalAlignment HorizontalAlignment { get; init; } = HorizontalAlignment.Center;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
    public FontChoice Font { get; init; } = FontChoice.Auto;
    public bool Uppercase { get; init; } = false;
    public TextOverflow Overflow { get; init; } = TextOverflow.Error;
}

public sealed record ClockSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.Clock;
    public ClockFormat Format { get; init; } = ClockFormat.Hour24;
    public bool ShowSeconds { get; init; } = false;
    public bool BlinkSeparator { get; init; } = false;
    public string TimeZone { get; init; } = "local";
    public string Color { get; init; } = "#FFFFFF";
    public HorizontalAlignment HorizontalAlignment { get; init; } = HorizontalAlignment.Center;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
    public FontChoice Font { get; init; } = FontChoice.Auto;
}

public sealed record DateSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.Date;
    public DateFormat Format { get; init; } = DateFormat.DayMonthFullYear;
    public WeekdayLanguage WeekdayLanguage { get; init; } = WeekdayLanguage.English;
    public string TimeZone { get; init; } = "local";
    public string Color { get; init; } = "#FFFFFF";
    public HorizontalAlignment HorizontalAlignment { get; init; } = HorizontalAlignment.Center;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
    public FontChoice Font { get; init; } = FontChoice.Auto;
    public TextOverflow Overflow { get; init; } = TextOverflow.Error;
}

public sealed record ScrollingTextSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.ScrollingText;
    public string Content { get; init; } = "SCROLLING TEXT";
    public string Color { get; init; } = "#FFFFFF";
    public FontChoice Font { get; init; } = FontChoice.Auto;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
    public bool Uppercase { get; init; } = false;
    /// <summary>Scroll speed in pixels per second (right-to-left).</summary>
    public double Speed { get; init; } = 10.0;
    /// <summary>Blank columns between the end of the text and its next repeat.</summary>
    public int Gap { get; init; } = 6;
}

public sealed record SystemMetricSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.SystemMetric;
    public MetricKind Metric { get; init; } = MetricKind.CpuLoad;
    /// <summary>Prefix label; null uses the metric's default (e.g. "CPU"), empty shows none.</summary>
    public string? Label { get; init; }
    public bool ShowUnit { get; init; } = true;
    public int Decimals { get; init; } = 0;
    public string Color { get; init; } = "#FFFFFF";
    public FontChoice Font { get; init; } = FontChoice.Auto;
    public HorizontalAlignment HorizontalAlignment { get; init; } = HorizontalAlignment.Center;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
    public TextOverflow Overflow { get; init; } = TextOverflow.Truncate;
}

public sealed record MetricBarSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.MetricBar;
    public MetricKind Metric { get; init; } = MetricKind.CpuLoad;
    /// <summary>Full-scale min/max; null uses the metric's natural range.</summary>
    public double? Min { get; init; }
    public double? Max { get; init; }
    public string Color { get; init; } = "#F2A3C3";
    public string TrackColor { get; init; } = "#2B1E2A";
    /// <summary>When true the bar fills from the right edge toward the left.</summary>
    public bool Reversed { get; init; } = false;
}

public sealed record BuiltInIconSettings : WidgetSettings
{
    public override WidgetType Type => WidgetType.BuiltInIcon;
    public IconGlyph Icon { get; init; } = IconGlyph.Blossom;
    public string Color { get; init; } = "#F7B7D2";
    public HorizontalAlignment HorizontalAlignment { get; init; } = HorizontalAlignment.Center;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
}

/// <summary>One discriminated widget and its typed settings. Port of WidgetConfig.</summary>
public sealed record WidgetConfig(WidgetSettings Settings)
{
    public WidgetType Type => Settings.Type;
}
