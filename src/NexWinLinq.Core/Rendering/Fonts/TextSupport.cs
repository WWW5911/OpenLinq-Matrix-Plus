using System.Text;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Rendering.Fonts;

/// <summary>
/// What the panel's bitmap fonts can actually draw, in terms a person can act on.
/// The fonts have upper-case Latin letters, digits and a handful of symbols — no
/// lower case and no CJK — so text is upper-cased, anything still unsupported is
/// dropped and reported, and width is checked before it becomes a render error.
/// </summary>
public static class TextSupport
{
    public sealed record Analysis(string Displayable, string Unsupported, bool HadLowercase)
    {
        public bool HasUnsupported => Unsupported.Length > 0;
    }

    private static readonly HashSet<char> Supported = BuildSupported();

    private static HashSet<char> BuildSupported()
    {
        var set = new HashSet<char>();
        foreach (var font in BuiltinFonts.Registry.Definitions)
            foreach (var c in font.Glyphs.Keys)
                set.Add(c);
        return set;
    }

    public static bool IsSupported(char c) => Supported.Contains(c);

    /// <summary>A short list of the supported symbols, for help text.</summary>
    public static string SupportedSymbols { get; } =
        string.Join(" ", Supported.Where(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)).OrderBy(c => c));

    /// <summary>Upper-case what can be, keep what a font can draw, and report the rest.</summary>
    public static Analysis Analyze(string input)
    {
        var shown = new StringBuilder(input.Length);
        var unsupported = new List<char>();
        bool hadLower = false;
        foreach (char raw in input)
        {
            char c = raw;
            if (char.IsLower(c))
            {
                char upper = char.ToUpperInvariant(c);
                if (Supported.Contains(upper)) { c = upper; hadLower = true; }
            }
            if (Supported.Contains(c)) shown.Append(c);
            else if (!char.IsWhiteSpace(c) && !unsupported.Contains(c)) unsupported.Add(c);
        }
        return new Analysis(shown.ToString(), new string(unsupported.ToArray()), hadLower);
    }

    /// <summary>True when the text fits the width in at least one native font.</summary>
    public static bool FitsWidth(string text, int width = Matrix900.MatrixWidth, int height = Matrix900.MatrixHeight)
    {
        if (text.Length == 0) return true;
        try
        {
            TextLayout.ResolveFont(BuiltinFonts.Registry, FontChoice.Auto, width, height, f =>
            {
                bool covered = f.SupportsAll(text);
                return new TextLayout.FitRequirement(covered, covered ? TextLayout.MeasureWidth(f, text) : null, f.GlyphHeight);
            });
            return true;
        }
        catch (FontTextException) { return false; }
    }
}
