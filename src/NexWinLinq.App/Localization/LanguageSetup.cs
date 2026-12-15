using System;
using Avalonia;
using Avalonia.Media;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.Localization;

/// <summary>Chooses the interface language at start-up and the fonts that suit it.</summary>
internal static class LanguageSetup
{
    /// <summary>
    /// The real app: the language saved in 設定 (Auto follows Windows). Development
    /// modes (<c>--selftest</c>, <c>--screenshot</c>, <c>--readme-images</c>) take
    /// <c>--lang zh-Hant|zh-Hans|en</c> instead and never read the person's settings.
    /// </summary>
    public static void Choose(string[] args, bool fromSettings)
    {
        int i = Array.IndexOf(args, "--lang");
        if (i >= 0 && i + 1 < args.Length) { L.UseCode(args[i + 1]); return; }
        if (fromSettings) L.Use(AppSettingsStore.Load().Language);
        else L.Use(AppLanguage.Auto);
    }

    /// <summary>
    /// Han characters look different in Traditional and Simplified Chinese; name the
    /// Windows font made for the language on screen, so Windows doesn't pick one
    /// meant for the other (or for Japanese).
    /// </summary>
    public static AppBuilder WithLanguageFonts(this AppBuilder builder)
    {
        string[] families = L.Current switch
        {
            L.SimplifiedChinese => new[] { "Microsoft YaHei UI", "Microsoft YaHei" },
            L.TraditionalChinese => new[] { "Microsoft JhengHei UI", "Microsoft JhengHei" },
            _ => Array.Empty<string>(),
        };
        if (families.Length == 0) return builder;
        return builder.With(new FontManagerOptions
        {
            FontFallbacks = Array.ConvertAll(families, f => new FontFallback { FontFamily = new FontFamily(f) }),
        });
    }
}
