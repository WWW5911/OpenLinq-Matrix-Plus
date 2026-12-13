namespace NexWinLinq.Core.Rendering.Fonts;

/// <summary>One immutable rectangular binary glyph bitmap (rows of '0'/'1').</summary>
public sealed class GlyphBitmap
{
    public string[] Rows { get; }
    public int Width => Rows[0].Length;
    public int Height => Rows.Length;

    public GlyphBitmap(string[] rows)
    {
        if (rows.Length == 0 || rows[0].Length == 0)
            throw new ArgumentException("Glyph must have at least one non-empty row.");
        int width = rows[0].Length;
        foreach (var row in rows)
        {
            if (row.Length != width)
                throw new ArgumentException("All glyph rows must have the same width.");
            foreach (var c in row)
                if (c != '0' && c != '1')
                    throw new ArgumentException("Glyph rows must contain only '0' and '1'.");
        }
        Rows = rows;
    }
}

/// <summary>One concrete bitmap font. Port of FontDefinition in fonts/models.py.</summary>
public sealed class FontDefinition
{
    public FontChoice FontId { get; }
    public string DisplayLabel { get; }
    public IReadOnlyDictionary<char, GlyphBitmap> Glyphs { get; }
    public int CharacterSpacing { get; }
    public int GlyphHeight { get; }

    public FontDefinition(FontChoice fontId, string displayLabel,
        IReadOnlyDictionary<char, GlyphBitmap> glyphs, int characterSpacing)
    {
        if (fontId == FontChoice.Auto) throw new ArgumentException("font_id must be concrete.");
        if (glyphs.Count == 0) throw new ArgumentException("font must have glyphs.");
        var heights = glyphs.Values.Select(g => g.Height).Distinct().ToList();
        if (heights.Count != 1) throw new ArgumentException("All glyphs must share one height.");
        FontId = fontId;
        DisplayLabel = displayLabel;
        Glyphs = glyphs;
        CharacterSpacing = characterSpacing;
        GlyphHeight = heights[0];
    }

    public bool Supports(char c) => Glyphs.ContainsKey(c);
    public bool SupportsAll(IEnumerable<char> chars) => chars.All(Supports);
    public int MaxGlyphWidth => Glyphs.Values.Max(g => g.Width);
}

/// <summary>Deterministic collection of concrete fonts. Port of FontRegistry.</summary>
public sealed class FontRegistry
{
    private readonly Dictionary<FontChoice, FontDefinition> _lookup;
    public IReadOnlyList<FontDefinition> Definitions { get; }

    public FontRegistry(IEnumerable<FontDefinition> definitions)
    {
        Definitions = definitions.ToList();
        _lookup = new Dictionary<FontChoice, FontDefinition>();
        foreach (var def in Definitions)
        {
            if (def.FontId == FontChoice.Auto) throw new ArgumentException("Auto is not concrete.");
            if (!_lookup.TryAdd(def.FontId, def)) throw new ArgumentException("Duplicate font.");
        }
    }

    public FontDefinition Resolve(FontChoice fontId)
    {
        if (fontId == FontChoice.Auto)
            throw new FontTextException(FontFailure.UnknownFont, "font");
        if (_lookup.TryGetValue(fontId, out var def)) return def;
        throw new FontTextException(FontFailure.UnknownFont, "font");
    }
}

public enum FontFailure
{
    UnknownFont,
    UnsupportedGlyph,
    ContentTooTall,
    ContentTooWide,
    RendererInvariant,
}

/// <summary>Categorized font/text failure. Port of FontTextError.</summary>
public sealed class FontTextException : Exception
{
    public FontFailure Category { get; }
    public string Field { get; }

    public FontTextException(FontFailure category, string field = "font")
        : base(category.ToString())
    {
        Category = category;
        Field = field;
    }
}
