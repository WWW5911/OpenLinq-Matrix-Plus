using NexWinLinq.Core.Rendering.Fonts;

namespace NexWinLinq.Core.Rendering.Widgets;

public enum WidgetType { Blank, Clock, StaticText, ScrollingText, Date, SystemMetric, MetricBar, BuiltInIcon }

public enum HorizontalAlignment { Start, Center, End }
public enum VerticalAlignment { Top, Center, Bottom }
public enum TextOverflow { Error, Truncate, Clip }
public enum ClockFormat { Hour12, Hour24 }
public enum DateFormat { DayMonthFullYear, DayMonthShortYear, DayMonth, WeekdayDayMonth }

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
    public string TimeZone { get; init; } = "local";
    public string Color { get; init; } = "#FFFFFF";
    public HorizontalAlignment HorizontalAlignment { get; init; } = HorizontalAlignment.Center;
    public VerticalAlignment VerticalAlignment { get; init; } = VerticalAlignment.Center;
    public FontChoice Font { get; init; } = FontChoice.Auto;
    public TextOverflow Overflow { get; init; } = TextOverflow.Error;
}

/// <summary>One discriminated widget and its typed settings. Port of WidgetConfig.</summary>
public sealed record WidgetConfig(WidgetSettings Settings)
{
    public WidgetType Type => Settings.Type;
}
