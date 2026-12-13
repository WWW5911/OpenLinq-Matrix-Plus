using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Rendering.Fonts;

/// <summary>
/// Deterministic text measurement, drawing, and native-font fitting.
/// Port of fonts/text.py and fonts/fit.py.
/// </summary>
public static class TextLayout
{
    public static string NormalizeText(string content, bool uppercase)
    {
        if (!uppercase) return content;
        var chars = content.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (chars[i] >= 'a' && chars[i] <= 'z')
                chars[i] = (char)(chars[i] - 32);
        return new string(chars);
    }

    public static int MeasureWidth(FontDefinition font, string text)
    {
        foreach (var c in text)
            if (!font.Supports(c))
                throw new FontTextException(FontFailure.UnsupportedGlyph, "content");
        int width = 0;
        foreach (var c in text) width += font.Glyphs[c].Width;
        if (text.Length > 0) width += font.CharacterSpacing * (text.Length - 1);
        return width;
    }

    public static int HorizontalOrigin(int available, int content, HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.Start => 0,
        HorizontalAlignment.Center => (available - content) / 2,
        _ => available - content,
    };

    public static int VerticalOrigin(int available, int content, VerticalAlignment alignment) => alignment switch
    {
        VerticalAlignment.Top => 0,
        VerticalAlignment.Center => (available - content) / 2,
        _ => available - content,
    };

    public static int DrawGlyph(RegionSurface surface, GlyphBitmap glyph, int originX, int originY, Rgb color)
    {
        int written = 0;
        for (int ry = 0; ry < glyph.Rows.Length; ry++)
        {
            var row = glyph.Rows[ry];
            for (int cx = 0; cx < row.Length; cx++)
                if (row[cx] == '1' && surface.SetPixel(originX + cx, originY + ry, color))
                    written++;
        }
        return written;
    }

    private static (string rendered, int width) TruncateToWidth(FontDefinition font, string text, int availableWidth)
    {
        var rendered = new System.Text.StringBuilder();
        int used = 0;
        foreach (var c in text)
        {
            int gw = font.Glyphs[c].Width;
            int candidate = used + (rendered.Length > 0 ? font.CharacterSpacing : 0) + gw;
            if (candidate > availableWidth) break;
            rendered.Append(c);
            used = candidate;
        }
        return (rendered.ToString(), used);
    }

    /// <summary>Normalize and draw non-animated text inside a local region surface.</summary>
    public static void DrawText(RegionSurface surface, string content, FontDefinition font, Rgb color,
        HorizontalAlignment hAlign, VerticalAlignment vAlign, TextOverflow overflow, bool uppercase = false)
    {
        string normalized = NormalizeText(content, uppercase);
        int fullWidth = MeasureWidth(font, normalized);
        if (font.GlyphHeight > surface.Height)
            throw new FontTextException(FontFailure.ContentTooTall, "font");

        string renderedText = normalized;
        int measuredWidth = fullWidth;
        if (overflow == TextOverflow.Error)
        {
            if (measuredWidth > surface.Width)
                throw new FontTextException(FontFailure.ContentTooWide, "content");
        }
        else if (overflow == TextOverflow.Truncate)
        {
            (renderedText, measuredWidth) = TruncateToWidth(font, normalized, surface.Width);
        }

        int originX = HorizontalOrigin(surface.Width, measuredWidth, hAlign);
        int originY = VerticalOrigin(surface.Height, font.GlyphHeight, vAlign);
        int cursorX = originX;
        for (int i = 0; i < renderedText.Length; i++)
        {
            var glyph = font.Glyphs[renderedText[i]];
            DrawGlyph(surface, glyph, cursorX, originY, color);
            cursorX += glyph.Width;
            if (i + 1 < renderedText.Length) cursorX += font.CharacterSpacing;
        }
    }

    // ---- font fitting -----------------------------------------------------

    public readonly record struct FitRequirement(bool Coverage, int? MinWidth, int MinHeight);

    private sealed record Candidate(FontChoice FontId, bool Coverage, bool FitsHeight, bool FitsWidth, bool Overall, string? Rejection);

    /// <summary>
    /// Resolve the concrete font for a selection, or throw a categorized failure.
    /// Port of analyze_font_fit + resolve_analyzed_font.
    /// </summary>
    public static FontDefinition ResolveFont(FontRegistry registry, FontChoice choice,
        int regionWidth, int regionHeight, Func<FontDefinition, FitRequirement> requirementFor)
    {
        if (regionWidth <= 0 || regionHeight <= 0)
            throw new FontTextException(FontFailure.RendererInvariant, "region");

        var candidates = new List<Candidate>();
        foreach (var fontId in BuiltinFonts.AutoFontPriority)
        {
            FontDefinition font;
            try { font = registry.Resolve(fontId); }
            catch (FontTextException) { continue; }

            var req = requirementFor(font);
            bool coverage = req.Coverage;
            bool fitsHeight = coverage && req.MinHeight <= regionHeight;
            bool fitsWidth = coverage && req.MinWidth is int mw && mw <= regionWidth;
            bool overall = fitsHeight && fitsWidth;
            string? rejection = !coverage ? "unsupported_characters"
                : !fitsHeight ? "too_tall"
                : !fitsWidth ? "too_wide"
                : null;
            candidates.Add(new Candidate(fontId, coverage, fitsHeight, fitsWidth, overall, rejection));
        }

        var fitting = candidates.Where(c => c.Overall).ToList();
        bool noSupport = !candidates.Any(c => c.Coverage);

        FontChoice? resolved;
        if (choice == FontChoice.Auto)
            resolved = fitting.Count > 0 ? fitting[0].FontId : null;
        else
            resolved = choice;

        if (resolved is null)
        {
            // Auto with nothing fitting.
            FontFailure category = noSupport ? FontFailure.UnsupportedGlyph : FontFailure.ContentTooTall;
            if (!noSupport && candidates.Any(c => c.Coverage && c.FitsHeight))
                category = FontFailure.ContentTooWide;
            throw new FontTextException(category, "font");
        }

        var chosen = candidates.FirstOrDefault(c => c.FontId == resolved.Value);
        if (chosen is null)
            throw new FontTextException(FontFailure.UnknownFont, "font");
        if (!chosen.Overall)
        {
            FontFailure category = chosen.Rejection switch
            {
                "unsupported_characters" => FontFailure.UnsupportedGlyph,
                "too_tall" => FontFailure.ContentTooTall,
                "too_wide" => FontFailure.ContentTooWide,
                _ => FontFailure.RendererInvariant,
            };
            throw new FontTextException(category, "font");
        }
        return registry.Resolve(resolved.Value);
    }
}
