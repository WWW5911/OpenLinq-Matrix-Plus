using System;
using Avalonia.Markup.Xaml;
using NexWinLinq.Core.Localization;

namespace NexWinLinq.App.Localization;

/// <summary>
/// <c>{i18n:T Key}</c> in XAML: the interface text for <c>Key</c> in the current
/// language. The language is fixed for the life of the window (changing it in 設定
/// reopens the app), so a plain string is enough; it also works inside a binding,
/// e.g. <c>StringFormat={i18n:T Main.AdjustTitle}</c>.
/// </summary>
public sealed class TExtension : MarkupExtension
{
    public TExtension() { }

    public TExtension(string key) => Key = key;

    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Key);
}
