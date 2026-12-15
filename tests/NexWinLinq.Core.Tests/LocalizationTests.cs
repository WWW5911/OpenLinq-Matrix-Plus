using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NexWinLinq.Core.Localization;
using Xunit;

namespace NexWinLinq.Core.Tests;

internal static class TestLanguage
{
    /// <summary>The other tests check Traditional Chinese text; don't let the machine's language decide.</summary>
    [ModuleInitializer]
    internal static void Init() => L.UseCode(L.TraditionalChinese);
}

public sealed class LocalizationTests
{
    private static readonly Regex Placeholder = new(@"\{(\d+)(:[^}]*)?\}");

    [Fact]
    public void EveryLanguageHasExactlyTheSameKeys()
    {
        var reference = L.Table(L.TraditionalChinese).Keys.ToHashSet();
        Assert.NotEmpty(reference);
        foreach (string code in L.Codes)
        {
            var keys = L.Table(code).Keys.ToHashSet();
            Assert.True(reference.SetEquals(keys),
                $"{code}: missing [{string.Join(", ", reference.Except(keys))}] extra [{string.Join(", ", keys.Except(reference))}]");
        }
    }

    [Fact]
    public void TranslationsKeepTheSamePlaceholdersAndAreNotEmpty()
    {
        var reference = L.Table(L.TraditionalChinese);
        foreach (string code in L.Codes)
            foreach (var (key, text) in L.Table(code))
            {
                Assert.False(string.IsNullOrWhiteSpace(text), $"{code}/{key} is empty");
                Assert.Equal(Placeholders(reference[key]), Placeholders(text));
                // a malformed format string would throw only when shown
                _ = string.Format(CultureInfo.InvariantCulture, text, "a", "b", "c");
            }
    }

    [Fact]
    public void EveryKeyTheCodeAndViewsUseExists()
    {
        var keys = L.Table(L.TraditionalChinese).Keys.ToHashSet();
        string src = Path.Combine(RepoRoot(), "src");
        var used = new SortedSet<string>();
        foreach (string file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".cs") || f.EndsWith(".axaml")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            // code only: comments may show examples such as {i18n:T Key}
            string text = string.Join('\n', File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//")));
            foreach (Match m in Regex.Matches(text, @"\bL\.[TF]\(""([^""]+)""")) used.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, @"\{i18n:T ([\w.]+)\}")) used.Add(m.Groups[1].Value);
        }
        Assert.True(used.Count > 150, $"only found {used.Count} uses — is the scan still looking in the right place?");
        var missing = used.Where(k => !keys.Contains(k)).ToList();
        Assert.True(missing.Count == 0, "keys used but not translated: " + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("zh-TW", L.TraditionalChinese)]
    [InlineData("zh-HK", L.TraditionalChinese)]
    [InlineData("zh-Hant", L.TraditionalChinese)]
    [InlineData("zh-CN", L.SimplifiedChinese)]
    [InlineData("zh-SG", L.SimplifiedChinese)]
    [InlineData("zh-Hans", L.SimplifiedChinese)]
    [InlineData("en-US", L.English)]
    [InlineData("ja-JP", L.English)]
    [InlineData("de-DE", L.English)]
    public void AutoFollowsTheWindowsDisplayLanguage(string culture, string expected)
        => Assert.Equal(expected, L.Resolve(AppLanguage.Auto, new CultureInfo(culture)));

    [Fact]
    public void AnExplicitChoiceWinsOverWindows()
    {
        var chinese = new CultureInfo("zh-TW");
        Assert.Equal(L.English, L.Resolve(AppLanguage.English, chinese));
        Assert.Equal(L.SimplifiedChinese, L.Resolve(AppLanguage.SimplifiedChinese, chinese));
    }

    [Fact]
    public void NumbersAreFormattedTheSameEverywhere()
        => Assert.Equal("每秒 1.5 張 · 穩定", L.F("Main.SpeedValue", 1.5, L.T("Main.SpeedStable")));

    [Fact]
    public void AnUnknownKeyShowsTheKeyInsteadOfFailing()
        => Assert.Equal("No.Such.Key", L.T("No.Such.Key"));

    private static string[] Placeholders(string text)
        => Placeholder.Matches(text).Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x).ToArray();

    private static string RepoRoot([CallerFilePath] string here = "")
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(here)!); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "NexWinLinq.sln"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }
}
