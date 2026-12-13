using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Fonts;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using Xunit;

namespace NexWinLinq.Core.Tests;

public class ProfileSerializerTests
{
    private static ProfileConfigV2 RichProfile() => new()
    {
        Brightness = 70,
        Canvas = new CanvasConfig { BackgroundColor = "#101018" },
        Effect = new ForegroundRainbowEffect { Direction = RainbowDirection.FrontToRear, Speed = 0.25 },
        Regions = new[]
        {
            new RegionConfig
            {
                Id = "clock", Name = "top clock", X = 0, Y = 0, Width = 45, Height = 10,
                BackgroundColor = "#000000",
                Widget = new WidgetConfig(new ClockSettings
                {
                    Format = ClockFormat.Hour12, ShowSeconds = true, BlinkSeparator = true,
                    TimeZone = "local", Color = "#F2A3C3", Font = FontChoice.Native5x9,
                    HorizontalAlignment = HorizontalAlignment.Start, VerticalAlignment = VerticalAlignment.Top,
                }),
            },
            new RegionConfig
            {
                Id = "text", X = 45, Y = 0, Width = 45, Height = 10, Enabled = false,
                Widget = new WidgetConfig(new StaticTextSettings
                {
                    Content = "HELLO", Color = "#FFFFFF", Uppercase = true,
                    Overflow = TextOverflow.Truncate, Font = FontChoice.Compact3x5,
                    HorizontalAlignment = HorizontalAlignment.End, VerticalAlignment = VerticalAlignment.Bottom,
                }),
            },
        },
    };

    [Fact]
    public void RoundTrip_PreservesEverything()
    {
        var original = RichProfile();
        string json = ProfileSerializer.Serialize(original);
        var back = ProfileSerializer.Deserialize(json);

        Assert.Equal(original.Brightness, back.Brightness);
        Assert.Equal(original.Canvas.BackgroundColor, back.Canvas.BackgroundColor);
        Assert.Equal(original.Canvas.Width, back.Canvas.Width);

        var fx = Assert.IsType<ForegroundRainbowEffect>(back.Effect);
        Assert.Equal(RainbowDirection.FrontToRear, fx.Direction);
        Assert.Equal(0.25, fx.Speed, 6);

        Assert.Equal(2, back.Regions.Count);

        var clock = back.Regions[0];
        Assert.Equal("clock", clock.Id);
        Assert.Equal("top clock", clock.Name);
        Assert.Equal((0, 0, 45, 10), (clock.X, clock.Y, clock.Width, clock.Height));
        Assert.Equal("#000000", clock.BackgroundColor);
        var cs = Assert.IsType<ClockSettings>(clock.Widget.Settings);
        Assert.Equal(ClockFormat.Hour12, cs.Format);
        Assert.True(cs.ShowSeconds);
        Assert.True(cs.BlinkSeparator);
        Assert.Equal("#F2A3C3", cs.Color);
        Assert.Equal(FontChoice.Native5x9, cs.Font);
        Assert.Equal(HorizontalAlignment.Start, cs.HorizontalAlignment);
        Assert.Equal(VerticalAlignment.Top, cs.VerticalAlignment);

        var text = back.Regions[1];
        Assert.False(text.Enabled);
        var ts = Assert.IsType<StaticTextSettings>(text.Widget.Settings);
        Assert.Equal("HELLO", ts.Content);
        Assert.True(ts.Uppercase);
        Assert.Equal(TextOverflow.Truncate, ts.Overflow);
        Assert.Equal(FontChoice.Compact3x5, ts.Font);
        Assert.Equal(HorizontalAlignment.End, ts.HorizontalAlignment);
        Assert.Equal(VerticalAlignment.Bottom, ts.VerticalAlignment);
    }

    [Fact]
    public void Deserialize_MinimalDefaults()
    {
        string json = """
        { "schema": 2, "regions": [ { "id": "d", "x": 0, "y": 0, "width": 90, "height": 10, "widget": { "type": "date" } } ] }
        """;
        var p = ProfileSerializer.Deserialize(json);
        var d = Assert.IsType<DateSettings>(p.Regions[0].Widget.Settings);
        Assert.Equal(DateFormat.DayMonthFullYear, d.Format);
        Assert.Equal("local", d.TimeZone);
        Assert.True(p.Regions[0].Enabled);
    }

    [Fact]
    public void Deserialize_RejectsUnknownWidget()
    {
        string json = """
        { "schema": 2, "regions": [ { "id": "x", "x": 0, "y": 0, "width": 1, "height": 1, "widget": { "type": "wat" } } ] }
        """;
        var ex = Assert.Throws<ProfileSerializer.ProfileFormatException>(() => ProfileSerializer.Deserialize(json));
        Assert.Contains("wat", ex.Message);
    }

    [Fact]
    public void Deserialize_RejectsBadSchema()
    {
        var ex = Assert.Throws<ProfileSerializer.ProfileFormatException>(
            () => ProfileSerializer.Deserialize("""{ "schema": 1, "regions": [] }"""));
        Assert.Contains("schema", ex.Message);
    }

    [Fact]
    public void Deserialize_RejectsMissingRequired()
    {
        string json = """
        { "schema": 2, "regions": [ { "id": "x", "y": 0, "width": 1, "height": 1, "widget": { "type": "blank" } } ] }
        """;
        var ex = Assert.Throws<ProfileSerializer.ProfileFormatException>(() => ProfileSerializer.Deserialize(json));
        Assert.Contains("'x'", ex.Message);
    }

    [Fact]
    public void Deserialize_RejectsOverlappingRegions()
    {
        string json = """
        { "schema": 2, "regions": [
          { "id": "a", "x": 0, "y": 0, "width": 50, "height": 10, "widget": { "type": "blank" } },
          { "id": "b", "x": 40, "y": 0, "width": 50, "height": 10, "widget": { "type": "blank" } }
        ] }
        """;
        Assert.Throws<ProfileSerializer.ProfileFormatException>(() => ProfileSerializer.Deserialize(json));
    }
}
