using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Fonts;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Runtime;

/// <summary>The kinds of thing a person can put on the panel from the main screen.</summary>
public enum SceneKind { Clock, Date, Text, Solid, Metrics, Blank, Animation, Design }

public sealed record ClockChoice
{
    public bool Hour24 { get; init; } = true;
    public bool ShowSeconds { get; init; }
    public string Color { get; init; } = SceneCatalog.DefaultColor;
    public bool Rainbow { get; init; }
}

public sealed record DateChoice
{
    public DateFormat Format { get; init; } = DateFormat.DayMonthFullYear;
    public string Color { get; init; } = SceneCatalog.DefaultColor;
    public bool Rainbow { get; init; }
}

public sealed record TextChoice
{
    public string Content { get; init; } = "SAKURA";
    public string Color { get; init; } = SceneCatalog.DefaultColor;
    public HorizontalAlignment Alignment { get; init; } = HorizontalAlignment.Center;
    public bool Marquee { get; init; }
    public bool Rainbow { get; init; }
}

public sealed record MetricsChoice
{
    public MetricKind[] Metrics { get; init; } = { MetricKind.CpuLoad, MetricKind.GpuTemp };
    public string Color { get; init; } = SceneCatalog.DefaultColor;
}

public sealed record SolidChoice
{
    public string Color { get; init; } = SceneCatalog.DefaultColor;
}

/// <summary>
/// What is selected on the main screen, plus the last settings of every card so
/// switching back to a card restores how the person left it. Saved with the
/// app settings; shared by the GUI and the background runner.
/// </summary>
public sealed record SceneSelection
{
    public SceneKind Kind { get; init; } = SceneKind.Clock;

    /// <summary>The animation or design file, for those kinds.</summary>
    public string? Path { get; init; }

    public ClockChoice Clock { get; init; } = new();
    public DateChoice Date { get; init; } = new();
    public TextChoice Text { get; init; } = new();
    public MetricsChoice Metrics { get; init; } = new();
    public SolidChoice Solid { get; init; } = new();

    public double AnimationFps { get; init; } = 1.0;
    public bool AnimationMirror { get; init; }
}

/// <summary>One thing a person can pick: a built-in scene, a bundled animation, or (later) a saved design.</summary>
public sealed record SceneEntry(SceneKind Kind, string Title, string Subtitle, string? Path = null);

/// <summary>Builds the panel scene for each built-in kind. The same code runs in the GUI and the tray runner.</summary>
public static class SceneCatalog
{
    /// <summary>Where bundled animations ship, next to the executable.</summary>
    public static string BundledAnimationsFolder { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "Animations");

    /// <summary>
    /// The built-in choices in display order — the main screen's cards and the tray's
    /// "換成其他畫面" menu are both made from this list, so they always agree.
    /// </summary>
    public static IReadOnlyList<SceneEntry> BuiltInEntries(string? animationsFolder = null)
    {
        animationsFolder ??= BundledAnimationsFolder;
        var entries = new List<SceneEntry>
        {
            new(SceneKind.Clock, L.T("Scene.Clock"), L.T("Scene.ClockSub")),
            new(SceneKind.Date, L.T("Scene.Date"), L.T("Scene.DateSub")),
            new(SceneKind.Text, L.T("Scene.Text"), L.T("Scene.TextSub")),
            new(SceneKind.Solid, L.T("Scene.Solid"), L.T("Scene.SolidSub")),
            new(SceneKind.Metrics, L.T("Scene.Metrics"), L.T("Scene.MetricsSub")),
        };
        if (Directory.Exists(animationsFolder))
            foreach (var file in Directory.GetFiles(animationsFolder, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                entries.Add(new SceneEntry(SceneKind.Animation, AnimationTitle(file), AnimationSubtitle(file), file));
        entries.Add(new SceneEntry(SceneKind.Blank, L.T("Scene.Blank"), L.T("Scene.BlankSub")));
        return entries;
    }

    /// <summary>Built-in choices plus the person's library ("我的畫面"), placed just before 全黑.</summary>
    public static IReadOnlyList<SceneEntry> AllEntries(SceneLibrary? library, string? animationsFolder = null)
    {
        var entries = BuiltInEntries(animationsFolder).ToList();
        if (library is null) return entries;
        int blank = entries.FindIndex(e => e.Kind == SceneKind.Blank);
        entries.InsertRange(blank < 0 ? entries.Count : blank, library.Entries());
        return entries;
    }

    /// <summary>The entry a selection refers to: the exact file first, then a file of the same name.</summary>
    public static SceneEntry? Find(IReadOnlyList<SceneEntry> entries, SceneSelection selection)
        => entries.FirstOrDefault(e => e.Kind == selection.Kind && e.Path is not null
                && string.Equals(e.Path, selection.Path, StringComparison.OrdinalIgnoreCase))
           ?? entries.FirstOrDefault(e => Matches(e, selection));

    /// <summary>A friendly name for an animation file.</summary>
    public static string AnimationTitle(string file) => BundledKey(file) switch
    {
        "sakura_frames" => L.T("Scene.Sakura"),
        "sakura_frames_dark" => L.T("Scene.SakuraDark"),
        _ => System.IO.Path.GetFileNameWithoutExtension(file),
    };

    /// <summary>The card's second line: tells the two sakura versions apart (dim background vs. LEDs off).</summary>
    public static string AnimationSubtitle(string file) => BundledKey(file) switch
    {
        "sakura_frames" => L.T("Scene.SakuraSub"),
        "sakura_frames_dark" => L.T("Scene.SakuraDarkSub"),
        _ => L.T("Scene.AnimationSub"),
    };

    private static string BundledKey(string file)
        => System.IO.Path.GetFileNameWithoutExtension(file).ToLowerInvariant();

    /// <summary>True when an entry is the one a selection refers to (files matched by name, so a moved build still finds them).</summary>
    public static bool Matches(SceneEntry entry, SceneSelection selection)
        => entry.Kind == selection.Kind
           && (entry.Path is null
               || string.Equals(System.IO.Path.GetFileName(entry.Path), System.IO.Path.GetFileName(selection.Path),
                   StringComparison.OrdinalIgnoreCase));

    public const string DefaultColor = "#F2A3C3";

    /// <summary>
    /// Animation speed range on the strip, in frames per second. 0 holds the current
    /// frame; up to 4.0 is stable on the hardware, above it the panel may
    /// occasionally stall on a frame (verified on a real Matrix900).
    /// </summary>
    public const double MinAnimationFps = 0.0;
    public const double MaxAnimationFps = 4.5;
    public const double StableAnimationFps = 4.0;

    public static double ClampAnimationFps(double fps) => Math.Clamp(fps, MinAnimationFps, MaxAnimationFps);
    public const double RainbowSpeed = 0.3;
    public const int MaxMetrics = 2;

    /// <summary>
    /// The scene for a selection. Animations are not scenes (they play frames);
    /// for them, and for a design file that can no longer be read, this returns null.
    /// </summary>
    public static ProfileConfigV2? Build(SceneSelection s, WeekdayLanguage weekdays = WeekdayLanguage.English) => s.Kind switch
    {
        SceneKind.Clock => Clock(s.Clock),
        SceneKind.Date => Date(s.Date, weekdays),
        SceneKind.Text => Text(s.Text),
        SceneKind.Solid => ScenePresets.SolidColor(s.Solid.Color),
        SceneKind.Metrics => Metrics(s.Metrics),
        SceneKind.Blank => ScenePresets.Blank(),
        SceneKind.Design => TryLoadDesign(s.Path),
        _ => null,
    };

    public static ProfileConfigV2 Clock(ClockChoice c) => Full("clock", new ClockSettings
    {
        Format = c.Hour24 ? ClockFormat.Hour24 : ClockFormat.Hour12,
        ShowSeconds = c.ShowSeconds,
        Color = c.Color,
    }, c.Rainbow);

    public static ProfileConfigV2 Date(DateChoice c, WeekdayLanguage weekdays) => Full("date", new DateSettings
    {
        Format = c.Format,
        WeekdayLanguage = weekdays,
        Color = c.Color,
        Overflow = TextOverflow.Truncate,
    }, c.Rainbow);

    /// <summary>
    /// Text is upper-cased and stripped to what the fonts can draw, so it never
    /// fails to render. If it fits, the largest fitting font is used; otherwise it
    /// is cut at the edge (the GUI offers the marquee instead).
    /// </summary>
    public static ProfileConfigV2 Text(TextChoice c)
    {
        string content = TextSupport.Analyze(c.Content).Displayable.Trim();
        if (content.Length == 0) content = " ";
        WidgetSettings widget = c.Marquee
            ? new ScrollingTextSettings { Content = content, Color = c.Color, Uppercase = true }
            : new StaticTextSettings
            {
                Content = content,
                Color = c.Color,
                HorizontalAlignment = c.Alignment,
                Uppercase = true,
                Overflow = TextSupport.FitsWidth(content) ? TextOverflow.Error : TextOverflow.Truncate,
            };
        return Full("text", widget, c.Rainbow);
    }

    /// <summary>
    /// One metric fills the panel. Two follow the physical strips — the first chosen
    /// on the 60-column strip, the second on the 30-column strip — so neither reading
    /// is split by the gap between them.
    /// </summary>
    public static ProfileConfigV2 Metrics(MetricsChoice c)
    {
        var kinds = c.Metrics.Distinct().Take(MaxMetrics).ToArray();
        if (kinds.Length == 0) kinds = new[] { MetricKind.CpuLoad };

        (int DeviceX, int Width)[] slots = kinds.Length == 1
            ? new[] { (0, Matrix900.MatrixWidth) }
            : new[] { (0, Matrix900.FirstSegmentColumns),
                      (Matrix900.FirstSegmentColumns, Matrix900.MatrixWidth - Matrix900.FirstSegmentColumns) };

        var regions = kinds.Select((kind, i) => new RegionConfig
        {
            Id = $"metric{i + 1}",
            X = Matrix900.LogicalXForDevice(slots[i].DeviceX, slots[i].Width),
            Y = 0,
            Width = slots[i].Width,
            Height = Matrix900.MatrixHeight,
            Widget = new WidgetConfig(new SystemMetricSettings
            {
                Metric = kind,
                Color = c.Color,
                Overflow = TextOverflow.Error,   // pick the largest font that fits, never cut a number
            }),
        }).ToArray();
        return new ProfileConfigV2 { Regions = regions };
    }

    public static bool UsesMetrics(ProfileConfigV2 profile)
        => profile.Regions.Any(r => r.Enabled && r.Widget.Settings is SystemMetricSettings or MetricBarSettings);

    private static ProfileConfigV2 Full(string id, WidgetSettings settings, bool rainbow) => new()
    {
        Effect = rainbow ? new ForegroundRainbowEffect { Speed = RainbowSpeed } : new NoDisplayEffect(),
        Regions = new[]
        {
            new RegionConfig
            {
                Id = id, X = 0, Y = 0, Width = Matrix900.MatrixWidth, Height = Matrix900.MatrixHeight,
                Widget = new WidgetConfig(settings),
            },
        },
    };

    private static ProfileConfigV2? TryLoadDesign(string? path)
    {
        try { return path is not null && File.Exists(path) ? ProfileSerializer.Deserialize(File.ReadAllText(path)) : null; }
        catch { return null; }
    }
}
