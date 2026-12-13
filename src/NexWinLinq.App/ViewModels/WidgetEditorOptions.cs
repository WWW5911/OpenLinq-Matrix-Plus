using System.Collections.Generic;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.App.ViewModels;

/// <summary>Shared enum option lists for the editor combo boxes.</summary>
public static class WidgetEditorOptions
{
    public static IReadOnlyList<WidgetType> WidgetTypes { get; } = new[]
    {
        WidgetType.Blank, WidgetType.StaticText, WidgetType.Clock, WidgetType.Date,
        WidgetType.ScrollingText, WidgetType.SystemMetric, WidgetType.MetricBar, WidgetType.BuiltInIcon,
    };

    public static IReadOnlyList<MetricKind> Metrics { get; } = new[]
    {
        MetricKind.CpuLoad, MetricKind.CpuTemp, MetricKind.GpuLoad, MetricKind.GpuTemp,
        MetricKind.MemoryUsed, MetricKind.FanRpm,
    };

    public static IReadOnlyList<IconGlyph> Icons { get; } = new[]
    {
        IconGlyph.Blossom, IconGlyph.Cpu, IconGlyph.Gpu, IconGlyph.Thermometer,
        IconGlyph.Fan, IconGlyph.Memory, IconGlyph.Heart,
    };

    public static IReadOnlyList<ClockFormat> ClockFormats { get; } = new[] { ClockFormat.Hour24, ClockFormat.Hour12 };

    public static IReadOnlyList<DateFormat> DateFormats { get; } = new[]
    {
        DateFormat.DayMonthFullYear, DateFormat.DayMonthShortYear, DateFormat.DayMonth, DateFormat.WeekdayDayMonth,
    };

    public static IReadOnlyList<HorizontalAlignment> Aligns { get; } = new[]
    {
        HorizontalAlignment.Start, HorizontalAlignment.Center, HorizontalAlignment.End,
    };
}
