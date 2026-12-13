using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Rendering.Scene;

/// <summary>Immutable output of one composition.</summary>
public sealed record RenderResult
{
    public required byte[] LogicalFramebuffer { get; init; }
    public required byte[] DeviceFramebuffer { get; init; }
    /// <summary>True when the frame changes continuously over animation time (e.g. a moving rainbow).</summary>
    public required bool AnimatedContent { get; init; }
}

/// <summary>
/// Composes one schema-v2 profile into logical and device framebuffers.
/// Port of src/nextuxlinq/rendering_v2/compositor.py. Composition happens in
/// logical space (x=0 = physical front); the verified mirror transform
/// device_x = 90 - x - width produces the device framebuffer.
/// </summary>
public sealed class Compositor
{
    public RenderResult Render(ProfileConfigV2 profile, DateTimeOffset generationTime, double animationTime,
        SystemMetricsSnapshot? metrics = null)
    {
        metrics ??= SystemMetricsSnapshot.Empty;
        var canvasColor = Rgb.FromHex(profile.Canvas.BackgroundColor);
        var logical = new RegionSurface(Matrix900.MatrixWidth, Matrix900.MatrixHeight, canvasColor);

        foreach (var region in profile.Regions)
        {
            if (!region.Enabled) continue;
            var regionColor = region.BackgroundColor is null ? canvasColor : Rgb.FromHex(region.BackgroundColor);
            var surface = new RegionSurface(region.Width, region.Height, regionColor);
            var context = new RenderContext
            {
                WallClock = generationTime,
                AnimationTime = animationTime,
                RegionWidth = region.Width,
                RegionHeight = region.Height,
                Metrics = metrics,
            };
            WidgetRenderers.Render(surface, region.Widget.Settings, context);
            CopyLocalSurface(logical, region, surface.ToBytes(), surface.ForegroundMask());
        }

        var logicalBytes = logical.ToBytes();
        logicalBytes = DisplayEffects.Apply(logicalBytes, logical.ForegroundMask(), profile.Effect,
            animationTime, Matrix900.MatrixWidth, Matrix900.MatrixHeight);

        bool animated = profile.Effect is ForegroundRainbowEffect { Speed: > 0 }
            || profile.Regions.Any(r => r.Enabled && r.Widget.Settings is ScrollingTextSettings { Speed: > 0 });

        var deviceBytes = LogicalToDevice(logicalBytes, profile, canvasColor);

        return new RenderResult
        {
            LogicalFramebuffer = logicalBytes,
            DeviceFramebuffer = deviceBytes,
            AnimatedContent = animated,
        };
    }

    private static void CopyLocalSurface(RegionSurface destination, RegionConfig region,
        byte[] localPayload, byte[] localMask)
    {
        int rowBytes = region.Width * Matrix900.RgbChannels;
        for (int localY = 0; localY < region.Height; localY++)
        {
            int start = localY * rowBytes;
            destination.WriteRgbRow(region.X, region.Y + localY, localPayload.AsSpan(start, rowBytes));
            int maskStart = localY * region.Width;
            destination.WriteMaskRow(region.X, region.Y + localY, localMask.AsSpan(maskStart, region.Width));
        }
    }

    private static byte[] LogicalToDevice(byte[] logicalFramebuffer, ProfileConfigV2 profile, Rgb background)
    {
        var device = new RegionSurface(Matrix900.MatrixWidth, Matrix900.MatrixHeight, background);
        foreach (var region in profile.Regions)
        {
            if (!region.Enabled) continue;
            int rawX = Matrix900.MatrixWidth - region.X - region.Width;
            int rowBytes = region.Width * Matrix900.RgbChannels;
            for (int localY = 0; localY < region.Height; localY++)
            {
                int source = ((region.Y + localY) * Matrix900.MatrixWidth + region.X) * Matrix900.RgbChannels;
                device.WriteRgbRow(rawX, region.Y + localY, logicalFramebuffer.AsSpan(source, rowBytes));
            }
        }
        return device.ToBytes();
    }
}
