using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Rendering.Scene;

/// <summary>The fixed physical Matrix900 canvas. Port of CanvasConfig.</summary>
public sealed record CanvasConfig
{
    public int Width { get; init; } = Matrix900.MatrixWidth;
    public int Height { get; init; } = Matrix900.MatrixHeight;
    public string BackgroundColor { get; init; } = "#000000";
}

/// <summary>One stable rectangle on the canvas. Port of RegionConfig.</summary>
public sealed record RegionConfig
{
    public required string Id { get; init; }
    public string? Name { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public bool Enabled { get; init; } = true;
    public string? BackgroundColor { get; init; }
    public required WidgetConfig Widget { get; init; }

    public void Validate()
    {
        if (X < 0 || Y < 0 || Width <= 0 || Height <= 0)
            throw new ArgumentException($"region {Id}: invalid geometry.");
        if (X + Width > Matrix900.MatrixWidth || Y + Height > Matrix900.MatrixHeight)
            throw new ArgumentException($"region {Id}: must fit inside the canvas.");
    }
}

/// <summary>One schema-v2 profile with absolute ordered regions. Port of ProfileConfigV2.</summary>
public sealed record ProfileConfigV2
{
    public int? Brightness { get; init; }
    public CanvasConfig Canvas { get; init; } = new();
    public IReadOnlyList<RegionConfig> Regions { get; init; } = Array.Empty<RegionConfig>();
    public DisplayEffect Effect { get; init; } = new NoDisplayEffect();

    public void Validate()
    {
        foreach (var r in Regions) r.Validate();
        // Overlap check (regions must not overlap).
        for (int i = 0; i < Regions.Count; i++)
            for (int j = i + 1; j < Regions.Count; j++)
                if (Overlap(Regions[i], Regions[j]))
                    throw new ArgumentException($"regions {Regions[i].Id} and {Regions[j].Id} overlap.");
    }

    private static bool Overlap(RegionConfig a, RegionConfig b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width &&
        a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
}
