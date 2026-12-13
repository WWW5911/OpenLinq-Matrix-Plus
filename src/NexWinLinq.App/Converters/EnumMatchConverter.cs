using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace NexWinLinq.App.Converters;

/// <summary>
/// True when the bound enum value's name equals the ConverterParameter string,
/// or one of several names separated by '|'. Used to show/hide per-widget-type
/// property controls in the editor.
/// </summary>
public sealed class EnumMatchConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is not string names) return false;
        string actual = value.ToString() ?? "";
        foreach (var name in names.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (string.Equals(actual, name, StringComparison.Ordinal))
                return true;
        return false;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
