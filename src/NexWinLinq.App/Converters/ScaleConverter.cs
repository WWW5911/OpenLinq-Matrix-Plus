using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace NexWinLinq.App.Converters;

/// <summary>Multiplies a numeric value by the ConverterParameter factor (for scaling pixel coords in overlays).</summary>
public sealed class ScaleConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double v = value switch { int i => i, double d => d, _ => 0 };
        double factor = parameter is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var f) ? f : 1;
        return v * factor;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
