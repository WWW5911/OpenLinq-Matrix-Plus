using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using Xunit;

namespace NexWinLinq.Core.Tests;

public class WidgetTests
{
    private static ProfileConfigV2 WithWidget(WidgetSettings settings) => new()
    {
        Regions = new[]
        {
            new RegionConfig
            {
                Id = "w", X = 0, Y = 0, Width = Matrix900.MatrixWidth, Height = Matrix900.MatrixHeight,
                Widget = new WidgetConfig(settings),
            },
        },
    };

    private static readonly SystemMetricsSnapshot Metrics = new()
    {
        CpuLoadPercent = 42, CpuTempC = 58, GpuLoadPercent = 71, GpuTempC = 64,
        MemoryUsedPercent = 37, FanRpm = 1200,
    };

    [Theory]
    [InlineData(MetricKind.CpuLoad)]
    [InlineData(MetricKind.CpuTemp)]
    [InlineData(MetricKind.GpuLoad)]
    [InlineData(MetricKind.MemoryUsed)]
    public void SystemMetric_RendersWithoutThrowing(MetricKind kind)
    {
        var profile = WithWidget(new SystemMetricSettings { Metric = kind });
        var result = new Compositor().Render(profile, DateTimeOffset.Now, 0, Metrics);
        Assert.Equal(Matrix900.FrameSize, result.DeviceFramebuffer.Length);
        Assert.True(LitPixels(result.DeviceFramebuffer) > 0, "metric text should light some pixels");
    }

    [Fact]
    public void SystemMetric_MissingSensorShowsDashes()
    {
        var profile = WithWidget(new SystemMetricSettings { Metric = MetricKind.FanRpm });
        // Empty metrics => value null => "--"; must still render.
        var result = new Compositor().Render(profile, DateTimeOffset.Now, 0, SystemMetricsSnapshot.Empty);
        Assert.True(LitPixels(result.DeviceFramebuffer) > 0);
    }

    [Fact]
    public void MetricBar_FillsProportionalToValue()
    {
        var profile = WithWidget(new MetricBarSettings { Metric = MetricKind.CpuLoad, Color = "#FF0000", TrackColor = "#000000" });
        var result = new Compositor().Render(profile, DateTimeOffset.Now, 0, Metrics);
        // 42% of 90 columns ~ 38 columns of red on the top row of the LOGICAL buffer.
        int red = CountColorInRow(result.LogicalFramebuffer, row: 0, r: 255, g: 0, b: 0);
        Assert.InRange(red, 34, 42);
    }

    [Fact]
    public void MetricBar_EmptyWhenNoValue()
    {
        var profile = WithWidget(new MetricBarSettings { Metric = MetricKind.CpuLoad, Color = "#FF0000", TrackColor = "#010203" });
        var result = new Compositor().Render(profile, DateTimeOffset.Now, 0, SystemMetricsSnapshot.Empty);
        int red = CountColorInRow(result.LogicalFramebuffer, row: 0, r: 255, g: 0, b: 0);
        Assert.Equal(0, red);
    }

    [Fact]
    public void ScrollingText_AnimatesOverTime()
    {
        var settings = new ScrollingTextSettings { Content = "HELLO WORLD", Speed = 10, Uppercase = true };
        var profile = WithWidget(settings);
        var compositor = new Compositor();
        var frame0 = compositor.Render(profile, DateTimeOffset.Now, 0.0, SystemMetricsSnapshot.Empty);
        var frame1 = compositor.Render(profile, DateTimeOffset.Now, 2.0, SystemMetricsSnapshot.Empty);
        Assert.True(frame0.AnimatedContent);
        Assert.False(frame0.DeviceFramebuffer.AsSpan().SequenceEqual(frame1.DeviceFramebuffer),
            "scrolling text should differ as animation time advances");
    }

    [Fact]
    public void BuiltInIcon_RendersCenteredGlyph()
    {
        var profile = WithWidget(new BuiltInIconSettings { Icon = IconGlyph.Heart, Color = "#FFFFFF" });
        var result = new Compositor().Render(profile, DateTimeOffset.Now, 0, SystemMetricsSnapshot.Empty);
        Assert.True(LitPixels(result.DeviceFramebuffer) > 0);
    }

    [Fact]
    public void NewWidgets_SurviveJsonRoundTrip()
    {
        var profile = new ProfileConfigV2
        {
            Regions = new[]
            {
                new RegionConfig { Id = "a", X = 0, Y = 0, Width = 22, Height = 10,
                    Widget = new WidgetConfig(new SystemMetricSettings { Metric = MetricKind.GpuTemp, Label = "G", Decimals = 1, ShowUnit = true }) },
                new RegionConfig { Id = "b", X = 23, Y = 0, Width = 22, Height = 10,
                    Widget = new WidgetConfig(new MetricBarSettings { Metric = MetricKind.MemoryUsed, Min = 0, Max = 100, Reversed = true, Color = "#00FF00" }) },
                new RegionConfig { Id = "c", X = 46, Y = 0, Width = 22, Height = 10,
                    Widget = new WidgetConfig(new ScrollingTextSettings { Content = "hi", Speed = 7.5, Gap = 4, Uppercase = true }) },
                new RegionConfig { Id = "d", X = 69, Y = 0, Width = 10, Height = 10,
                    Widget = new WidgetConfig(new BuiltInIconSettings { Icon = IconGlyph.Fan }) },
            },
        };
        var back = ProfileSerializer.Deserialize(ProfileSerializer.Serialize(profile));

        var sm = Assert.IsType<SystemMetricSettings>(back.Regions[0].Widget.Settings);
        Assert.Equal(MetricKind.GpuTemp, sm.Metric);
        Assert.Equal("G", sm.Label);
        Assert.Equal(1, sm.Decimals);

        var mb = Assert.IsType<MetricBarSettings>(back.Regions[1].Widget.Settings);
        Assert.Equal(MetricKind.MemoryUsed, mb.Metric);
        Assert.True(mb.Reversed);
        Assert.Equal(0, mb.Min);
        Assert.Equal(100, mb.Max);

        var st = Assert.IsType<ScrollingTextSettings>(back.Regions[2].Widget.Settings);
        Assert.Equal(7.5, st.Speed, 6);
        Assert.Equal(4, st.Gap);

        var bi = Assert.IsType<BuiltInIconSettings>(back.Regions[3].Widget.Settings);
        Assert.Equal(IconGlyph.Fan, bi.Icon);
    }

    // ---- helpers ----------------------------------------------------------

    private static int LitPixels(byte[] frame)
    {
        int lit = 0;
        for (int i = 0; i < frame.Length; i += 3)
            if (frame[i] != 0 || frame[i + 1] != 0 || frame[i + 2] != 0) lit++;
        return lit;
    }

    private static int CountColorInRow(byte[] frame, int row, int r, int g, int b)
    {
        int count = 0;
        int w = Matrix900.MatrixWidth;
        for (int x = 0; x < w; x++)
        {
            int o = (row * w + x) * 3;
            if (frame[o] == r && frame[o + 1] == g && frame[o + 2] == b) count++;
        }
        return count;
    }
}
