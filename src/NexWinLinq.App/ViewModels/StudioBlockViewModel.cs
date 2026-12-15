using NexWinLinq.Core.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Fonts;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using HAlign = NexWinLinq.Core.Rendering.Widgets.HorizontalAlignment;

namespace NexWinLinq.App.ViewModels;

/// <summary>What a block in the studio shows, in words a beginner knows.</summary>
public enum BlockKind { Text, Marquee, Clock, Date, Metric, Bar, Icon }

/// <summary>A choice with a Chinese label, for combo boxes.</summary>
public sealed record LabeledOption<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Everything about a block, as a value (undo/redo snapshots).</summary>
public sealed record BlockState(
    BlockKind Kind, int DeviceX, int Y, int Width, int Height,
    string Text, string Color, HAlign Alignment, bool Hour24, bool ShowSeconds,
    DateFormat DateFormat, MetricKind Metric, IconGlyph Icon, double Speed);

/// <summary>
/// One block on the studio's strip. Positions are DEVICE columns — the same
/// left-to-right order the preview and the physical strips use (0…59 is the
/// 60-column strip, 60…89 the 30-column strip); conversion to the compositor's
/// logical coordinates happens only when a profile is built.
/// </summary>
public partial class StudioBlockViewModel : ObservableObject
{
    /// <summary>Studio drawing scale: pixels per LED, and the gap drawn between the two strips.</summary>
    public const double Scale = 10;
    public const double Gap = 14;
    public const int MinWidth = 4;

    public static double CanvasWidth => Matrix900.MatrixWidth * Scale + Gap;
    public static double CanvasHeight => Matrix900.MatrixHeight * Scale;

    /// <summary>The LED column under a pixel on the studio canvas (the gap belongs to the second strip).</summary>
    public static int ColumnAt(double px)
    {
        double split = Matrix900.FirstSegmentColumns * Scale;
        int col = px < split ? (int)Math.Floor(px / Scale)
                : px < split + Gap ? Matrix900.FirstSegmentColumns
                : Matrix900.FirstSegmentColumns + (int)Math.Floor((px - split - Gap) / Scale);
        return Math.Clamp(col, 0, Matrix900.MatrixWidth - 1);
    }

    private static double LeftPx(int col) => col < Matrix900.FirstSegmentColumns ? col * Scale : col * Scale + Gap;
    private static double RightPx(int end) => end <= Matrix900.FirstSegmentColumns ? end * Scale : end * Scale + Gap;

    public StudioBlockViewModel(BlockKind kind) => _kind = kind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KindName), nameof(IsText), nameof(IsMarquee), nameof(IsClock),
        nameof(IsDate), nameof(IsMetric), nameof(IsIcon), nameof(HasText), nameof(HasAlignment))]
    private BlockKind _kind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PxLeft), nameof(PxWidth), nameof(CrossesGap))]
    private int _deviceX;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PxTop))]
    private int _y;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PxWidth), nameof(CrossesGap))]
    private int _width = 30;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PxHeight))]
    private int _height = Matrix900.MatrixHeight;

    [ObservableProperty] private string _text = "HELLO";
    [ObservableProperty] private string _color = SceneCatalog_DefaultColor;
    [ObservableProperty] private HAlign _alignment = HAlign.Center;
    [ObservableProperty] private bool _hour24 = true;
    [ObservableProperty] private bool _showSeconds;
    [ObservableProperty] private DateFormat _dateFormat = DateFormat.DayMonth;
    [ObservableProperty] private MetricKind _metric = MetricKind.CpuLoad;
    [ObservableProperty] private IconGlyph _icon = IconGlyph.Blossom;
    [ObservableProperty] private double _speed = 10;

    /// <summary>Selected in the studio (drawn highlighted, edited on the right).</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>Why this block cannot be drawn (too narrow for its content), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    private const string SceneCatalog_DefaultColor = Core.Runtime.SceneCatalog.DefaultColor;

    public bool HasProblem => Problem is not null;

    // ---- geometry for the overlay ---------------------------------------------

    public double PxLeft => LeftPx(DeviceX);
    public double PxWidth => RightPx(DeviceX + Width) - LeftPx(DeviceX);
    public double PxTop => Y * Scale;
    public double PxHeight => Height * Scale;

    /// <summary>Spans both strips, so the gap will split what it shows.</summary>
    public bool CrossesGap => DeviceX < Matrix900.FirstSegmentColumns && DeviceX + Width > Matrix900.FirstSegmentColumns;

    // ---- names and which controls apply ------------------------------------------

    public string KindName => NameOf(Kind);

    public static string NameOf(BlockKind kind) => kind switch
    {
        BlockKind.Text => L.T("Block.Text"),
        BlockKind.Marquee => L.T("Block.Marquee"),
        BlockKind.Clock => L.T("Block.Clock"),
        BlockKind.Date => L.T("Block.Date"),
        BlockKind.Metric => L.T("Block.Metric"),
        BlockKind.Bar => L.T("Block.Bar"),
        _ => L.T("Block.Icon"),
    };

    public bool IsText => Kind == BlockKind.Text;
    public bool IsMarquee => Kind == BlockKind.Marquee;
    public bool IsClock => Kind == BlockKind.Clock;
    public bool IsDate => Kind == BlockKind.Date;
    public bool IsMetric => Kind is BlockKind.Metric or BlockKind.Bar;
    public bool IsIcon => Kind == BlockKind.Icon;
    public bool HasText => Kind is BlockKind.Text or BlockKind.Marquee;
    public bool HasAlignment => Kind is BlockKind.Text or BlockKind.Icon;

    // ---- two-way helpers for radio buttons and combo boxes ----------------------------

    public bool Hour12 { get => !Hour24; set { if (value) Hour24 = false; } }
    partial void OnHour24Changed(bool value) => OnPropertyChanged(nameof(Hour12));

    public bool AlignLeft { get => Alignment == HAlign.Start; set { if (value) Alignment = HAlign.Start; } }
    public bool AlignCenter { get => Alignment == HAlign.Center; set { if (value) Alignment = HAlign.Center; } }
    public bool AlignRight { get => Alignment == HAlign.End; set { if (value) Alignment = HAlign.End; } }

    partial void OnAlignmentChanged(HAlign value)
    {
        OnPropertyChanged(nameof(AlignLeft));
        OnPropertyChanged(nameof(AlignCenter));
        OnPropertyChanged(nameof(AlignRight));
    }

    public bool DateFull { get => DateFormat == DateFormat.DayMonthFullYear; set { if (value) DateFormat = DateFormat.DayMonthFullYear; } }
    public bool DateShort { get => DateFormat == DateFormat.DayMonthShortYear; set { if (value) DateFormat = DateFormat.DayMonthShortYear; } }
    public bool DateDayMonth { get => DateFormat == DateFormat.DayMonth; set { if (value) DateFormat = DateFormat.DayMonth; } }
    public bool DateWeekday { get => DateFormat == DateFormat.WeekdayDayMonth; set { if (value) DateFormat = DateFormat.WeekdayDayMonth; } }

    partial void OnDateFormatChanged(DateFormat value)
    {
        OnPropertyChanged(nameof(DateFull));
        OnPropertyChanged(nameof(DateShort));
        OnPropertyChanged(nameof(DateDayMonth));
        OnPropertyChanged(nameof(DateWeekday));
    }

    public static IReadOnlyList<LabeledOption<MetricKind>> MetricOptions { get; } = new[]
    {
        new LabeledOption<MetricKind>(MetricKind.CpuLoad, L.T("Metric.CpuLoad")),
        new LabeledOption<MetricKind>(MetricKind.CpuTemp, L.T("Metric.CpuTemp")),
        new LabeledOption<MetricKind>(MetricKind.GpuLoad, L.T("Metric.GpuLoad")),
        new LabeledOption<MetricKind>(MetricKind.GpuTemp, L.T("Metric.GpuTemp")),
        new LabeledOption<MetricKind>(MetricKind.MemoryUsed, L.T("Metric.Memory")),
        new LabeledOption<MetricKind>(MetricKind.FanRpm, L.T("Metric.Fan")),
    };

    public static IReadOnlyList<LabeledOption<IconGlyph>> IconOptions { get; } = new[]
    {
        new LabeledOption<IconGlyph>(IconGlyph.Blossom, L.T("Icon.Blossom")),
        new LabeledOption<IconGlyph>(IconGlyph.Heart, L.T("Icon.Heart")),
        new LabeledOption<IconGlyph>(IconGlyph.Cpu, "CPU"),
        new LabeledOption<IconGlyph>(IconGlyph.Gpu, L.T("Icon.Gpu")),
        new LabeledOption<IconGlyph>(IconGlyph.Thermometer, L.T("Icon.Thermometer")),
        new LabeledOption<IconGlyph>(IconGlyph.Fan, L.T("Icon.Fan")),
        new LabeledOption<IconGlyph>(IconGlyph.Memory, L.T("Icon.Memory")),
    };

    public IReadOnlyList<LabeledOption<MetricKind>> Metrics => MetricOptions;
    public IReadOnlyList<LabeledOption<IconGlyph>> Icons => IconOptions;

    public LabeledOption<MetricKind>? MetricOption
    {
        get => MetricOptions.FirstOrDefault(o => o.Value == Metric);
        set { if (value is not null) Metric = value.Value; }
    }

    public LabeledOption<IconGlyph>? IconOption
    {
        get => IconOptions.FirstOrDefault(o => o.Value == Icon);
        set { if (value is not null) Icon = value.Value; }
    }

    partial void OnMetricChanged(MetricKind value) => OnPropertyChanged(nameof(MetricOption));
    partial void OnIconChanged(IconGlyph value) => OnPropertyChanged(nameof(IconOption));

    public Color ColorValue
    {
        get => Avalonia.Media.Color.TryParse(Color, out var c) ? c : Colors.White;
        set => Color = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
    }

    partial void OnColorChanged(string value) => OnPropertyChanged(nameof(ColorValue));

    // ---- text hints (same plain-language help as the main screen) -------------------

    public string? TextUnsupportedHint
    {
        get
        {
            var a = TextSupport.Analyze(Text ?? "");
            return a.HasUnsupported ? L.F("Studio.BlockUnsupported", a.Unsupported) : null;
        }
    }

    public bool TextLowercaseHint => TextSupport.Analyze(Text ?? "").HadLowercase;

    public bool TextTooLong => Kind == BlockKind.Text
        && !TextSupport.FitsWidth(TextSupport.Analyze(Text ?? "").Displayable.Trim(), Width, Height);

    partial void OnTextChanged(string value) => RaiseTextHints();
    partial void OnWidthChanged(int value) => RaiseTextHints();
    partial void OnKindChanged(BlockKind value) => RaiseTextHints();

    private void RaiseTextHints()
    {
        OnPropertyChanged(nameof(TextUnsupportedHint));
        OnPropertyChanged(nameof(TextLowercaseHint));
        OnPropertyChanged(nameof(TextTooLong));
    }

    // ---- to and from the profile model ------------------------------------------------

    public BlockState Capture() => new(Kind, DeviceX, Y, Width, Height, Text, Color, Alignment, Hour24, ShowSeconds,
        DateFormat, Metric, Icon, Speed);

    public static StudioBlockViewModel FromState(BlockState s) => new(s.Kind)
    {
        DeviceX = s.DeviceX, Y = s.Y, Width = s.Width, Height = s.Height, Text = s.Text, Color = s.Color,
        Alignment = s.Alignment, Hour24 = s.Hour24, ShowSeconds = s.ShowSeconds, DateFormat = s.DateFormat,
        Metric = s.Metric, Icon = s.Icon, Speed = s.Speed,
    };

    /// <summary>This block as a region (converted to the compositor's logical x).</summary>
    public RegionConfig ToRegion(string id, WeekdayLanguage weekdays) => new()
    {
        Id = id,
        X = Matrix900.LogicalXForDevice(DeviceX, Width),
        Y = Y,
        Width = Width,
        Height = Height,
        Widget = new WidgetConfig(BuildSettings(weekdays)),
    };

    private WidgetSettings BuildSettings(WeekdayLanguage weekdays)
    {
        string content = TextSupport.Analyze(Text ?? "").Displayable.Trim();
        if (content.Length == 0) content = " ";
        TextOverflow FitOr(string sample) => TextSupport.FitsWidth(sample, Width, Height) ? TextOverflow.Error : TextOverflow.Truncate;

        return Kind switch
        {
            BlockKind.Text => new StaticTextSettings
            {
                Content = content, Color = Color, HorizontalAlignment = Alignment, Uppercase = true, Overflow = FitOr(content),
            },
            BlockKind.Marquee => new ScrollingTextSettings { Content = content, Color = Color, Speed = Speed, Uppercase = true },
            BlockKind.Clock => new ClockSettings
            {
                Format = Hour24 ? ClockFormat.Hour24 : ClockFormat.Hour12, ShowSeconds = ShowSeconds, Color = Color,
            },
            // The largest font in which every possible date of this format fits; cut only if none does.
            BlockKind.Date => new DateSettings
            {
                Format = DateFormat, WeekdayLanguage = weekdays, Color = Color,
                Overflow = WidgetRenderers.DateCandidates(DateFormat, weekdays).All(c => TextSupport.FitsWidth(c, Width, Height))
                    ? TextOverflow.Error : TextOverflow.Truncate,
            },
            BlockKind.Metric => new SystemMetricSettings
            {
                Metric = Metric, Color = Color,
                Overflow = FitOr($"{SystemMetricsSnapshot.Label(Metric)} 100{SystemMetricsSnapshot.Unit(Metric)}"),
            },
            BlockKind.Bar => new MetricBarSettings { Metric = Metric, Color = Color },
            _ => new BuiltInIconSettings { Icon = Icon, Color = Color, HorizontalAlignment = Alignment },
        };
    }

    /// <summary>A block for an existing region (device x recovered from the logical x).</summary>
    public static StudioBlockViewModel FromRegion(RegionConfig r)
    {
        var b = new StudioBlockViewModel(BlockKind.Text)
        {
            DeviceX = Matrix900.LogicalXForDevice(r.X, r.Width),   // the mirror is its own inverse
            Y = r.Y, Width = r.Width, Height = r.Height,
        };
        switch (r.Widget.Settings)
        {
            case StaticTextSettings s: b.Kind = BlockKind.Text; b.Text = s.Content; b.Color = s.Color; b.Alignment = s.HorizontalAlignment; break;
            case ScrollingTextSettings s: b.Kind = BlockKind.Marquee; b.Text = s.Content; b.Color = s.Color; b.Speed = s.Speed; break;
            case ClockSettings s: b.Kind = BlockKind.Clock; b.Color = s.Color; b.Hour24 = s.Format == ClockFormat.Hour24; b.ShowSeconds = s.ShowSeconds; break;
            case DateSettings s: b.Kind = BlockKind.Date; b.Color = s.Color; b.DateFormat = s.Format; break;
            case SystemMetricSettings s: b.Kind = BlockKind.Metric; b.Color = s.Color; b.Metric = s.Metric; break;
            case MetricBarSettings s: b.Kind = BlockKind.Bar; b.Color = s.Color; b.Metric = s.Metric; break;
            case BuiltInIconSettings s: b.Kind = BlockKind.Icon; b.Color = s.Color; b.Icon = s.Icon; b.Alignment = s.HorizontalAlignment; break;
            default: b.Kind = BlockKind.Text; b.Text = ""; break;      // a blank region
        }
        return b;
    }

    /// <summary>A sensible starting width for a new block of a kind.</summary>
    public static int DefaultWidth(BlockKind kind) => kind switch
    {
        BlockKind.Icon => 10,
        BlockKind.Marquee => 40,
        _ => 30,
    };
}
