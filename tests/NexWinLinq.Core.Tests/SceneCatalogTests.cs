using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Fonts;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;
using Xunit;

namespace NexWinLinq.Core.Tests;

public class TextSupportTests
{
    [Fact]
    public void Analyze_UppercasesAndReportsWhatCannotBeShown()
    {
        var a = TextSupport.Analyze("hello 你好!");
        Assert.Equal("HELLO !", a.Displayable);
        Assert.Equal("你好", a.Unsupported);
        Assert.True(a.HadLowercase);
        Assert.True(a.HasUnsupported);
    }

    [Fact]
    public void Analyze_PlainSupportedTextIsUntouched()
    {
        var a = TextSupport.Analyze("CPU 42%");
        Assert.Equal("CPU 42%", a.Displayable);
        Assert.False(a.HasUnsupported);
        Assert.False(a.HadLowercase);
    }

    [Fact]
    public void FitsWidth_DistinguishesShortAndLongText()
    {
        Assert.True(TextSupport.FitsWidth("SAKURA"));
        Assert.False(TextSupport.FitsWidth("THIS SENTENCE IS FAR TOO LONG FOR NINETY COLUMNS"));
    }
}

public class WeekdayTests
{
    private static readonly DateTime Monday = new(2026, 12, 14);

    [Fact]
    public void English_IsTheDefault()
        => Assert.Equal("MON 14.12.", WidgetRenderers.FormatDate(Monday, DateFormat.WeekdayDayMonth));

    [Fact]
    public void German_StillAvailable()
        => Assert.Equal("MO. 14.12.", WidgetRenderers.FormatDate(Monday, DateFormat.WeekdayDayMonth, WeekdayLanguage.German));

    [Fact]
    public void ProfilesWithoutTheField_ReadAsGerman_ForNexTuxLinqCompatibility()
    {
        string json = """
        { "schema": 2, "regions": [ { "id": "d", "x": 0, "y": 0, "width": 90, "height": 10,
          "widget": { "type": "date", "format": "weekdayDayMonth" } } ] }
        """;
        var d = Assert.IsType<DateSettings>(ProfileSerializer.Deserialize(json).Regions[0].Widget.Settings);
        Assert.Equal(WeekdayLanguage.German, d.WeekdayLanguage);
    }

    [Fact]
    public void English_RoundTrips()
    {
        var profile = SceneCatalog.Date(new DateChoice { Format = DateFormat.WeekdayDayMonth }, WeekdayLanguage.English);
        var back = ProfileSerializer.Deserialize(ProfileSerializer.Serialize(profile));
        Assert.Equal(WeekdayLanguage.English, Assert.IsType<DateSettings>(back.Regions[0].Widget.Settings).WeekdayLanguage);
    }
}

public class SceneCatalogTests
{
    private static readonly SystemMetricsSnapshot Metrics = new() { CpuLoadPercent = 42, GpuTempC = 64, MemoryUsedPercent = 37 };

    private static byte[] Render(ProfileConfigV2 p) => new Compositor().Render(p, DateTimeOffset.Now, 0, Metrics).DeviceFramebuffer;

    [Fact]
    public void EveryBuiltInKind_Renders()
    {
        var selection = new SceneSelection();
        foreach (var kind in new[] { SceneKind.Clock, SceneKind.Date, SceneKind.Text, SceneKind.Solid, SceneKind.Metrics, SceneKind.Blank })
        {
            var profile = SceneCatalog.Build(selection with { Kind = kind });
            Assert.NotNull(profile);
            Assert.Equal(Matrix900.FrameSize, Render(profile!).Length);
        }
    }

    [Fact]
    public void Text_WithChineseAndLowercase_NeverFails()
    {
        var profile = SceneCatalog.Text(new TextChoice { Content = "hello 你好" });
        Assert.Contains(Render(profile), b => b != 0);
    }

    [Fact]
    public void Text_TooLong_IsCutNotAnError()
    {
        var profile = SceneCatalog.Text(new TextChoice { Content = "THIS SENTENCE IS FAR TOO LONG FOR NINETY COLUMNS" });
        Render(profile);   // must not throw
        var s = Assert.IsType<StaticTextSettings>(profile.Regions[0].Widget.Settings);
        Assert.Equal(TextOverflow.Truncate, s.Overflow);
    }

    [Fact]
    public void Text_Marquee_UsesScrollingWidget()
        => Assert.IsType<ScrollingTextSettings>(SceneCatalog.Text(new TextChoice { Marquee = true }).Regions[0].Widget.Settings);

    [Fact]
    public void Metrics_TwoShareThePanel_ExtraOnesAreDropped()
    {
        var profile = SceneCatalog.Metrics(new MetricsChoice
        {
            Metrics = new[] { MetricKind.CpuLoad, MetricKind.GpuTemp, MetricKind.MemoryUsed },
        });
        Assert.Equal(2, profile.Regions.Count);
        Assert.Equal(90, profile.Regions.Sum(r => r.Width));
        Render(profile);
    }

    [Fact]
    public void Metrics_FollowThePhysicalStrips_FirstChosenOnTheBigStrip()
    {
        var profile = SceneCatalog.Metrics(new MetricsChoice { Metrics = new[] { MetricKind.CpuLoad, MetricKind.GpuTemp } });
        var first = profile.Regions[0];
        var second = profile.Regions[1];

        // In device columns: first block 0..59 (60-column strip), second 60..89 (30-column strip).
        Assert.Equal(0, Matrix900.MatrixWidth - first.X - first.Width);
        Assert.Equal(Matrix900.FirstSegmentColumns, first.Width);
        Assert.Equal(Matrix900.FirstSegmentColumns, Matrix900.MatrixWidth - second.X - second.Width);
        Assert.Equal(MetricKind.CpuLoad, Assert.IsType<SystemMetricSettings>(first.Widget.Settings).Metric);

        // And the rendered device frame really has the CPU reading in the 60-column strip.
        var frame = Render(profile);
        bool LitIn(int from, int to)
        {
            for (int y = 0; y < Matrix900.MatrixHeight; y++)
                for (int x = from; x < to; x++)
                    if (frame[(y * Matrix900.MatrixWidth + x) * 3] != 0) return true;
            return false;
        }
        Assert.True(LitIn(0, 60));
        Assert.True(LitIn(60, 90));
    }

    [Fact]
    public void Rainbow_SetsTheEffect()
        => Assert.IsType<ForegroundRainbowEffect>(SceneCatalog.Clock(new ClockChoice { Rainbow = true }).Effect);

    [Theory]
    [InlineData(-1.0, 0.0)]
    [InlineData(0.0, 0.0)]      // 0 holds the current frame
    [InlineData(1.5, 1.5)]
    [InlineData(4.5, 4.5)]
    [InlineData(5.0, 4.5)]      // 5 fps stalled the panel in practice
    public void AnimationSpeed_IsClampedTo0Through4_5(double asked, double expected)
        => Assert.Equal(expected, SceneCatalog.ClampAnimationFps(asked), 6);

    [Fact]
    public void Animation_IsNotAScene()
        => Assert.Null(SceneCatalog.Build(new SceneSelection { Kind = SceneKind.Animation, Path = "x.json" }));
}

public class AppSettingsTests
{
    [Fact]
    public void RoundTrips_WithEnumsAsWords()
    {
        var settings = new AppSettings
        {
            CloseAction = CloseAction.Background,
            StartWithWindows = false,
            WeekdayLanguage = WeekdayLanguage.German,
            Brightness = 70,
            Scene = new SceneSelection
            {
                Kind = SceneKind.Text,
                Text = new TextChoice { Content = "HI", Marquee = true, Alignment = HorizontalAlignment.End },
                Metrics = new MetricsChoice { Metrics = new[] { MetricKind.MemoryUsed } },
                AnimationFps = 1.5,
            },
        };

        string json = AppSettingsStore.Serialize(settings);
        Assert.Contains("\"background\"", json);
        Assert.Contains("\"memoryUsed\"", json);

        var back = AppSettingsStore.Deserialize(json);
        Assert.Equal(CloseAction.Background, back.CloseAction);
        Assert.False(back.StartWithWindows);
        Assert.Equal(WeekdayLanguage.German, back.WeekdayLanguage);
        Assert.Equal(70, back.Brightness);
        Assert.Equal(SceneKind.Text, back.Scene.Kind);
        Assert.True(back.Scene.Text.Marquee);
        Assert.Equal(HorizontalAlignment.End, back.Scene.Text.Alignment);
        Assert.Equal(new[] { MetricKind.MemoryUsed }, back.Scene.Metrics.Metrics);
        Assert.Equal(1.5, back.Scene.AnimationFps, 6);
    }

    [Fact]
    public void MissingOrCorruptFile_GivesDefaults()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nexwinlinq-settings-{Guid.NewGuid():N}.json");
        Assert.Equal(CloseAction.Ask, AppSettingsStore.Load(path).CloseAction);
        File.WriteAllText(path, "{ nope");
        try { Assert.True(AppSettingsStore.Load(path).StartWithWindows); }
        finally { File.Delete(path); }
    }
}
