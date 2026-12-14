using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Fonts;

namespace NexWinLinq.Core.Rendering.Widgets;

/// <summary>Context supplied to a widget renderer. Port of RenderContext.</summary>
public sealed record RenderContext
{
    public required DateTimeOffset WallClock { get; init; }
    public required double AnimationTime { get; init; }
    public required int RegionWidth { get; init; }
    public required int RegionHeight { get; init; }
    public SystemMetricsSnapshot Metrics { get; init; } = SystemMetricsSnapshot.Empty;
}

/// <summary>
/// Deterministic widget renderers (static text, clock, date). Ports of the
/// corresponding modules under src/nextuxlinq/rendering_v2/widgets/.
/// </summary>
public static class WidgetRenderers
{
    private const string ClockCharacters = "0123456789:";
    private static readonly string[] GermanWeekdayAbbreviations =
        { "MO.", "DI.", "MI.", "DO.", "FR.", "SA.", "SO." };
    private static readonly string[] EnglishWeekdayAbbreviations =
        { "MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN" };

    private static string[] Weekdays(WeekdayLanguage language)
        => language == WeekdayLanguage.German ? GermanWeekdayAbbreviations : EnglishWeekdayAbbreviations;

    public static void Render(RegionSurface surface, WidgetSettings settings, RenderContext context)
    {
        switch (settings)
        {
            case BlankSettings: return; // region background only
            case StaticTextSettings s: RenderStaticText(surface, s); return;
            case ClockSettings s: RenderClock(surface, s, context); return;
            case DateSettings s: RenderDate(surface, s, context); return;
            case ScrollingTextSettings s: RenderScrollingText(surface, s, context); return;
            case SystemMetricSettings s: RenderSystemMetric(surface, s, context); return;
            case MetricBarSettings s: RenderMetricBar(surface, s, context); return;
            case BuiltInIconSettings s: RenderBuiltInIcon(surface, s); return;
            default:
                throw new NotSupportedException($"Widget '{settings.Type}' is not yet implemented in {AppInfo.Name}.");
        }
    }

    // ---- static text ------------------------------------------------------

    private static void RenderStaticText(RegionSurface surface, StaticTextSettings s)
    {
        var registry = BuiltinFonts.Registry;
        string normalized = TextLayout.NormalizeText(s.Content, s.Uppercase);
        bool requireWidth = s.Overflow == TextOverflow.Error;

        var font = TextLayout.ResolveFont(registry, s.Font, surface.Width, surface.Height, f =>
        {
            bool coverage = font_covers(f, normalized);
            int? minWidth = coverage ? (requireWidth ? TextLayout.MeasureWidth(f, normalized) : 1) : null;
            return new TextLayout.FitRequirement(coverage, minWidth, f.GlyphHeight);
        });

        TextLayout.DrawText(surface, normalized, font, Rgb.FromHex(s.Color),
            s.HorizontalAlignment, s.VerticalAlignment, s.Overflow);
    }

    // ---- clock ------------------------------------------------------------

    public static string FormatClock(DateTime value, ClockFormat format, bool showSeconds)
    {
        string hour = format == ClockFormat.Hour24
            ? value.Hour.ToString("D2")
            : (value.Hour % 12 == 0 ? 12 : value.Hour % 12).ToString();
        string result = $"{hour}:{value.Minute:D2}";
        if (showSeconds) result += $":{value.Second:D2}";
        return result;
    }

    private static int ClockMinimumWidth(FontDefinition font, ClockSettings s)
    {
        IEnumerable<string> hours = s.Format == ClockFormat.Hour24
            ? Enumerable.Range(0, 24).Select(h => h.ToString("D2"))
            : Enumerable.Range(1, 12).Select(h => h.ToString());
        var twoDigit = Enumerable.Range(0, 60).Select(v => v.ToString("D2")).ToList();
        int hourWidth = hours.Max(v => TextLayout.MeasureWidth(font, v));
        int minuteWidth = twoDigit.Max(v => TextLayout.MeasureWidth(font, v));
        int sepWidth = font.Glyphs[':'].Width;
        int width = hourWidth + sepWidth + minuteWidth + font.CharacterSpacing * 2;
        if (s.ShowSeconds) width += sepWidth + minuteWidth + font.CharacterSpacing * 2;
        return width;
    }

    private static void RenderClock(RegionSurface surface, ClockSettings s, RenderContext context)
    {
        var registry = BuiltinFonts.Registry;
        DateTime value = ResolveWallClock(context.WallClock, s.TimeZone);
        string text = FormatClock(value, s.Format, s.ShowSeconds);

        var font = TextLayout.ResolveFont(registry, s.Font, surface.Width, surface.Height, f =>
        {
            bool coverage = font_covers(f, ClockCharacters);
            int? minWidth = coverage ? ClockMinimumWidth(f, s) : null;
            return new TextLayout.FitRequirement(coverage, minWidth, f.GlyphHeight);
        });

        int measured = TextLayout.MeasureWidth(font, text);
        int originX = TextLayout.HorizontalOrigin(surface.Width, measured, s.HorizontalAlignment);
        int originY = TextLayout.VerticalOrigin(surface.Height, font.GlyphHeight, s.VerticalAlignment);
        var color = Rgb.FromHex(s.Color);
        bool separatorsVisible = !s.BlinkSeparator || PyMod(context.AnimationTime, 1.0) < 0.5;

        int cursorX = originX;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            var glyph = font.Glyphs[c];
            if (c != ':' || separatorsVisible)
                TextLayout.DrawGlyph(surface, glyph, cursorX, originY, color);
            cursorX += glyph.Width;
            if (i + 1 < text.Length) cursorX += font.CharacterSpacing;
        }
    }

    // ---- date -------------------------------------------------------------

    public static string FormatDate(DateTime value, DateFormat format, WeekdayLanguage language = WeekdayLanguage.English)
    {
        string dayMonth = $"{value.Day:D2}.{value.Month:D2}.";
        return format switch
        {
            DateFormat.DayMonthFullYear => $"{dayMonth}{value.Year:D4}",
            DateFormat.DayMonthShortYear => $"{dayMonth}{value.Year % 100:D2}",
            DateFormat.DayMonth => dayMonth,
            DateFormat.WeekdayDayMonth => $"{Weekdays(language)[PythonWeekday(value)]} {dayMonth}",
            _ => throw new NotSupportedException("date format unavailable"),
        };
    }

    /// <summary>The widest strings a date format can produce (used to pick a font that always fits).</summary>
    public static string[] DateCandidates(DateFormat format, WeekdayLanguage language) => format switch
    {
        DateFormat.DayMonthFullYear => new[] { "88.88.8888" },
        DateFormat.DayMonthShortYear => new[] { "88.88.88" },
        DateFormat.DayMonth => new[] { "88.88." },
        DateFormat.WeekdayDayMonth => Weekdays(language).Select(w => $"{w} 88.88.").ToArray(),
        _ => throw new NotSupportedException("date format unavailable"),
    };

    private static void RenderDate(RegionSurface surface, DateSettings s, RenderContext context)
    {
        var registry = BuiltinFonts.Registry;
        DateTime value = ResolveWallClock(context.WallClock, s.TimeZone);
        string text = FormatDate(value, s.Format, s.WeekdayLanguage);
        var candidates = DateCandidates(s.Format, s.WeekdayLanguage);
        var required = new HashSet<char>("0123456789");
        foreach (var cand in candidates) foreach (var c in cand) required.Add(c);
        bool requireWidth = s.Overflow == TextOverflow.Error;

        var font = TextLayout.ResolveFont(registry, s.Font, surface.Width, surface.Height, f =>
        {
            bool coverage = required.All(f.Supports);
            int? minWidth = coverage ? (requireWidth ? candidates.Max(c => TextLayout.MeasureWidth(f, c)) : 1) : null;
            return new TextLayout.FitRequirement(coverage, minWidth, f.GlyphHeight);
        });

        TextLayout.DrawText(surface, text, font, Rgb.FromHex(s.Color),
            s.HorizontalAlignment, s.VerticalAlignment, s.Overflow);
    }

    // ---- scrolling text ---------------------------------------------------

    private static void RenderScrollingText(RegionSurface surface, ScrollingTextSettings s, RenderContext context)
    {
        var registry = BuiltinFonts.Registry;
        string text = TextLayout.NormalizeText(s.Content, s.Uppercase);
        if (text.Length == 0) return;

        // Coverage + height only; scrolling makes width irrelevant to fit.
        var font = TextLayout.ResolveFont(registry, s.Font, surface.Width, surface.Height, f =>
            new TextLayout.FitRequirement(font_covers(f, text), font_covers(f, text) ? 1 : null, f.GlyphHeight));

        int textWidth = TextLayout.MeasureWidth(font, text);
        int gap = Math.Max(0, s.Gap);
        int period = textWidth + gap;
        if (period <= 0) return;

        int originY = TextLayout.VerticalOrigin(surface.Height, font.GlyphHeight, s.VerticalAlignment);
        var color = Rgb.FromHex(s.Color);
        double distance = context.AnimationTime * s.Speed;
        int offset = (int)Math.Floor(PyMod(distance, period));

        // Draw as many repeats as needed to cover the viewport while scrolling left.
        for (int baseX = -offset; baseX < surface.Width; baseX += period)
            DrawTextAt(surface, text, font, color, baseX, originY);
    }

    private static void DrawTextAt(RegionSurface surface, string text, FontDefinition font, Rgb color, int x, int y)
    {
        int cursorX = x;
        for (int i = 0; i < text.Length; i++)
        {
            var glyph = font.Glyphs[text[i]];
            // Skip glyphs fully outside the surface for efficiency; SetPixel still clips.
            if (cursorX + glyph.Width > 0 && cursorX < surface.Width)
                TextLayout.DrawGlyph(surface, glyph, cursorX, y, color);
            cursorX += glyph.Width;
            if (i + 1 < text.Length) cursorX += font.CharacterSpacing;
        }
    }

    // ---- system metric (text) --------------------------------------------

    private static void RenderSystemMetric(RegionSurface surface, SystemMetricSettings s, RenderContext context)
    {
        string label = s.Label ?? SystemMetricsSnapshot.Label(s.Metric);
        double? value = context.Metrics.Get(s.Metric);
        string valueStr = value is double v
            ? Math.Round(v, Math.Max(0, s.Decimals)).ToString($"F{Math.Max(0, s.Decimals)}")
            : "--";
        string unit = s.ShowUnit ? SystemMetricsSnapshot.Unit(s.Metric) : "";
        string text = (label.Length > 0 ? label + " " : "") + valueStr + unit;

        var registry = BuiltinFonts.Registry;
        bool requireWidth = s.Overflow == TextOverflow.Error;
        var font = TextLayout.ResolveFont(registry, s.Font, surface.Width, surface.Height, f =>
        {
            bool coverage = font_covers(f, text);
            int? minWidth = coverage ? (requireWidth ? TextLayout.MeasureWidth(f, text) : 1) : null;
            return new TextLayout.FitRequirement(coverage, minWidth, f.GlyphHeight);
        });

        TextLayout.DrawText(surface, text, font, Rgb.FromHex(s.Color),
            s.HorizontalAlignment, s.VerticalAlignment, s.Overflow);
    }

    // ---- metric bar -------------------------------------------------------

    private static void RenderMetricBar(RegionSurface surface, MetricBarSettings s, RenderContext context)
    {
        var (dMin, dMax) = SystemMetricsSnapshot.DefaultRange(s.Metric);
        double min = s.Min ?? dMin;
        double max = s.Max ?? dMax;
        double span = max - min;
        double value = context.Metrics.Get(s.Metric) ?? min;
        double fraction = span <= 0 ? 0 : Math.Clamp((value - min) / span, 0.0, 1.0);

        surface.FillRect(0, 0, surface.Width, surface.Height, Rgb.FromHex(s.TrackColor));
        int fill = (int)Math.Round(fraction * surface.Width);
        if (fill <= 0) return;
        int x = s.Reversed ? surface.Width - fill : 0;
        surface.FillRect(x, 0, fill, surface.Height, Rgb.FromHex(s.Color), effectEligible: true);
    }

    // ---- built-in icon ----------------------------------------------------

    private static void RenderBuiltInIcon(RegionSurface surface, BuiltInIconSettings s)
    {
        var icon = BuiltinIcons.Get(s.Icon);
        int originX = TextLayout.HorizontalOrigin(surface.Width, icon.Width, s.HorizontalAlignment);
        int originY = TextLayout.VerticalOrigin(surface.Height, icon.Height, s.VerticalAlignment);
        var color = Rgb.FromHex(s.Color);
        for (int y = 0; y < icon.Height; y++)
            for (int x = 0; x < icon.Width; x++)
                if (icon.At(x, y))
                    surface.SetPixel(originX + x, originY + y, color);
    }

    // ---- helpers ----------------------------------------------------------

    private static bool font_covers(FontDefinition font, string text)
    {
        foreach (var c in text) if (!font.Supports(c)) return false;
        return true;
    }

    private static double PyMod(double value, double modulus)
    {
        double r = value % modulus;
        return r < 0 ? r + modulus : r;
    }

    private static int PythonWeekday(DateTime value) => ((int)value.DayOfWeek + 6) % 7; // Monday=0

    /// <summary>Resolve the wall clock into the configured time zone.</summary>
    private static DateTime ResolveWallClock(DateTimeOffset wallClock, string timeZone)
    {
        if (string.Equals(timeZone, "local", StringComparison.Ordinal))
            return wallClock.LocalDateTime;
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
            return TimeZoneInfo.ConvertTime(wallClock, tz).DateTime;
        }
        catch
        {
            return wallClock.LocalDateTime;
        }
    }
}
