using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace NexWinLinq.Core.Localization;

/// <summary>The language the interface is shown in. <see cref="Auto"/> follows Windows.</summary>
public enum AppLanguage
{
    Auto,
    TraditionalChinese,
    SimplifiedChinese,
    English,
}

/// <summary>
/// The interface text, one table per language (<c>Localization/Strings/*.json</c>,
/// embedded). The language is chosen once at start-up (<see cref="Use"/>); changing it
/// in 設定 restarts the window. A key missing from a table falls back to Traditional
/// Chinese, then to the key itself, so a gap never breaks the screen.
/// </summary>
public static class L
{
    public const string TraditionalChinese = "zh-Hant";
    public const string SimplifiedChinese = "zh-Hans";
    public const string English = "en";

    public static IReadOnlyList<string> Codes { get; } = new[] { TraditionalChinese, SimplifiedChinese, English };

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Tables = new();
    private static IReadOnlyDictionary<string, string>? _current;
    private static IReadOnlyDictionary<string, string>? _fallback;

    /// <summary>The language code in use ("zh-Hant", "zh-Hans" or "en").</summary>
    public static string Current { get; private set; } = Resolve(AppLanguage.Auto);

    /// <summary>Switch the interface language (call before any window is created).</summary>
    public static void Use(AppLanguage language) => UseCode(Resolve(language));

    public static void UseCode(string code)
    {
        Current = Codes.Contains(code) ? code : English;
        _current = Table(Current);
    }

    /// <summary>The code an <see cref="AppLanguage"/> stands for; Auto looks at the Windows display language.</summary>
    public static string Resolve(AppLanguage language, CultureInfo? uiCulture = null) => language switch
    {
        AppLanguage.TraditionalChinese => TraditionalChinese,
        AppLanguage.SimplifiedChinese => SimplifiedChinese,
        AppLanguage.English => English,
        _ => FromCulture(uiCulture ?? CultureInfo.CurrentUICulture),
    };

    /// <summary>zh-TW / zh-HK / zh-MO / zh-Hant → Traditional; other Chinese → Simplified; anything else → English.</summary>
    public static string FromCulture(CultureInfo culture)
    {
        for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
        {
            string name = c.Name;
            if (name.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("zh-Hant-", StringComparison.OrdinalIgnoreCase) ||
                name is "zh-TW" or "zh-HK" or "zh-MO" or "zh-CHT")
                return TraditionalChinese;
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                return SimplifiedChinese;
        }
        return English;
    }

    /// <summary>The text for <paramref name="key"/> in the current language.</summary>
    public static string T(string key)
    {
        _current ??= Table(Current);
        if (_current.TryGetValue(key, out var text)) return text;
        _fallback ??= Table(TraditionalChinese);
        return _fallback.TryGetValue(key, out text) ? text : key;
    }

    /// <summary>The text for <paramref name="key"/> with {0}, {1:0.0} … filled in (numbers in invariant form, e.g. 1.5).</summary>
    public static string F(string key, params object?[] args) => string.Format(CultureInfo.InvariantCulture, T(key), args);

    /// <summary>A whole language table (used by tests and by the language picker).</summary>
    public static IReadOnlyDictionary<string, string> Table(string code)
    {
        lock (Tables)
        {
            if (Tables.TryGetValue(code, out var table)) return table;
            using var stream = typeof(L).Assembly.GetManifestResourceStream($"Strings.{code}.json");
            table = stream is null
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
            Tables[code] = table;
            return table;
        }
    }
}
