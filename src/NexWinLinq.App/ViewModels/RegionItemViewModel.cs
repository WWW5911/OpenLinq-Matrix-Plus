using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.App.ViewModels;

/// <summary>One editable region in the free-layout editor: geometry plus a widget and its settings.</summary>
public partial class RegionItemViewModel : ObservableObject
{
    [ObservableProperty] private string _id = "region";
    [ObservableProperty] private int _x;
    [ObservableProperty] private int _y;
    [ObservableProperty] private int _width = 45;
    [ObservableProperty] private int _height = 10;
    [ObservableProperty] private bool _enabled = true;

    [ObservableProperty] private WidgetType _widgetType = WidgetType.StaticText;

    // Shared widget settings (only those relevant to WidgetType are read).
    [ObservableProperty] private string _text = "TEXT";
    [ObservableProperty] private string _color = "#F2A3C3";
    [ObservableProperty] private HorizontalAlignment _align = HorizontalAlignment.Center;
    [ObservableProperty] private bool _uppercase = true;
    [ObservableProperty] private ClockFormat _clockFormat = ClockFormat.Hour24;
    [ObservableProperty] private bool _showSeconds;
    [ObservableProperty] private DateFormat _dateFormat = DateFormat.DayMonthFullYear;
    [ObservableProperty] private MetricKind _metric = MetricKind.CpuLoad;
    [ObservableProperty] private IconGlyph _icon = IconGlyph.Blossom;
    [ObservableProperty] private double _speed = 10;

    // Combo sources (static, shared).
    public IReadOnlyList<WidgetType> WidgetTypes => WidgetEditorOptions.WidgetTypes;
    public IReadOnlyList<MetricKind> Metrics => WidgetEditorOptions.Metrics;
    public IReadOnlyList<IconGlyph> Icons => WidgetEditorOptions.Icons;
    public IReadOnlyList<ClockFormat> ClockFormats => WidgetEditorOptions.ClockFormats;
    public IReadOnlyList<DateFormat> DateFormats => WidgetEditorOptions.DateFormats;
    public IReadOnlyList<HorizontalAlignment> Aligns => WidgetEditorOptions.Aligns;

    public RegionConfig ToRegionConfig() => new()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? "region" : Id.Trim(),
        X = X, Y = Y, Width = Width, Height = Height, Enabled = Enabled,
        Widget = new WidgetConfig(BuildSettings()),
    };

    private WidgetSettings BuildSettings() => WidgetType switch
    {
        WidgetType.Blank => new BlankSettings(),
        WidgetType.StaticText => new StaticTextSettings
        {
            Content = Text, Color = Color, HorizontalAlignment = Align, Uppercase = Uppercase,
            Overflow = TextOverflow.Truncate,
        },
        WidgetType.Clock => new ClockSettings
        {
            Format = ClockFormat, ShowSeconds = ShowSeconds, Color = Color, HorizontalAlignment = Align,
        },
        WidgetType.Date => new DateSettings
        {
            Format = DateFormat, Color = Color, HorizontalAlignment = Align, Overflow = TextOverflow.Truncate,
        },
        WidgetType.ScrollingText => new ScrollingTextSettings
        {
            Content = Text, Color = Color, Speed = Speed, Uppercase = Uppercase,
        },
        WidgetType.SystemMetric => new SystemMetricSettings
        {
            Metric = Metric, Color = Color, HorizontalAlignment = Align, Overflow = TextOverflow.Truncate,
        },
        WidgetType.MetricBar => new MetricBarSettings { Metric = Metric, Color = Color },
        WidgetType.BuiltInIcon => new BuiltInIconSettings { Icon = Icon, Color = Color, HorizontalAlignment = Align },
        _ => new BlankSettings(),
    };

    public static RegionItemViewModel FromRegionConfig(RegionConfig r)
    {
        var vm = new RegionItemViewModel
        {
            Id = r.Id, X = r.X, Y = r.Y, Width = r.Width, Height = r.Height, Enabled = r.Enabled,
            WidgetType = r.Widget.Type,
        };
        switch (r.Widget.Settings)
        {
            case StaticTextSettings s:
                vm.Text = s.Content; vm.Color = s.Color; vm.Align = s.HorizontalAlignment; vm.Uppercase = s.Uppercase;
                break;
            case ClockSettings s:
                vm.Color = s.Color; vm.Align = s.HorizontalAlignment; vm.ClockFormat = s.Format; vm.ShowSeconds = s.ShowSeconds;
                break;
            case DateSettings s:
                vm.Color = s.Color; vm.Align = s.HorizontalAlignment; vm.DateFormat = s.Format;
                break;
            case ScrollingTextSettings s:
                vm.Text = s.Content; vm.Color = s.Color; vm.Speed = s.Speed; vm.Uppercase = s.Uppercase;
                break;
            case SystemMetricSettings s:
                vm.Color = s.Color; vm.Align = s.HorizontalAlignment; vm.Metric = s.Metric;
                break;
            case MetricBarSettings s:
                vm.Color = s.Color; vm.Metric = s.Metric;
                break;
            case BuiltInIconSettings s:
                vm.Color = s.Color; vm.Align = s.HorizontalAlignment; vm.Icon = s.Icon;
                break;
        }
        return vm;
    }
}
