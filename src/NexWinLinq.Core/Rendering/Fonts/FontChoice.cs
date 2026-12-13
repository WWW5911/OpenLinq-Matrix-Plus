namespace NexWinLinq.Core.Rendering.Fonts;

/// <summary>Native bitmap font selection. Port of FontChoice in widget_models.py.</summary>
public enum FontChoice
{
    Auto,
    Compact3x5,
    Legacy3x7,
    Legacy5x7,
    Native4x9,
    Native5x9,
    Native5x10,
}

public static class FontChoiceExtensions
{
    public static string Value(this FontChoice choice) => choice switch
    {
        FontChoice.Auto => "auto",
        FontChoice.Compact3x5 => "3x5",
        FontChoice.Legacy3x7 => "3x7",
        FontChoice.Legacy5x7 => "5x7",
        FontChoice.Native4x9 => "4x9",
        FontChoice.Native5x9 => "5x9",
        FontChoice.Native5x10 => "5x10",
        _ => throw new ArgumentOutOfRangeException(nameof(choice)),
    };

    public static FontChoice ParseFontChoice(string value) => value switch
    {
        "auto" => FontChoice.Auto,
        "3x5" => FontChoice.Compact3x5,
        "3x7" => FontChoice.Legacy3x7,
        "5x7" => FontChoice.Legacy5x7,
        "4x9" => FontChoice.Native4x9,
        "5x9" => FontChoice.Native5x9,
        "5x10" => FontChoice.Native5x10,
        _ => throw new ArgumentException($"Unknown font: {value}"),
    };
}
