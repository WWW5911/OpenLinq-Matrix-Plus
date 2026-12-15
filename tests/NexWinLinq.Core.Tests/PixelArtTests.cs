using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Pixels;
using NexWinLinq.Core.Runtime;
using Xunit;

namespace NexWinLinq.Core.Tests;

public class PixelArtTests
{
    private static readonly Rgb Pink = Rgb.FromHex("#F0508C");

    [Fact]
    public void Pixel_OffIsUnlit_OnIsColourScaledByBrightness()
    {
        Assert.Equal(Rgb.Black, Pixel.Off.Output);
        Assert.Equal(Pink, Pixel.Lit(Pink).Output);
        Assert.Equal(new Rgb(120, 40, 70), Pixel.Lit(Pink, 50).Output);
        Assert.Equal(Rgb.Black, Pixel.Lit(Pink, 0).Output);
    }

    [Fact]
    public void Edit_OffKeepsColour_OnRestoresIt_ColourSwitchesOn()
    {
        var f = new PixelFrame();
        f.Apply(new[] { new PixelEdit { X = 3, Y = 2, Color = Pink, Brightness = 40 } });
        Assert.Equal(Pixel.Lit(Pink, 40), f[3, 2]);

        f.Apply(new[] { new PixelEdit { X = 3, Y = 2, On = false } });
        Assert.False(f[3, 2].On);
        Assert.Equal(Rgb.Black, f[3, 2].Output);

        f.Apply(new[] { new PixelEdit { X = 3, Y = 2, On = true } });
        Assert.Equal(Pixel.Lit(Pink, 40), f[3, 2]);
    }

    [Fact]
    public void Edit_RectangleCoversBothCorners_AndOutOfRangeChangesNothing()
    {
        var f = new PixelFrame();
        f.Apply(new[] { new PixelEdit { X = 58, Y = 0, X2 = 61, Y2 = 9, Color = Pink } });
        Assert.True(f[58, 0].On && f[61, 9].On && f[60, 5].On);
        Assert.False(f[57, 0].On || f[62, 0].On);

        var ex = Assert.Throws<PixelFormatException>(() => f.Apply(new[]
        {
            new PixelEdit { X = 0, Y = 0, On = false },
            new PixelEdit { X = 90, Y = 0, Color = Pink },
        }));
        Assert.Contains("x must be 0–89", ex.Message);
        Assert.True(f[58, 0].On);                              // the valid edit before it was not applied either
    }

    [Fact]
    public void PaletteForm_RoundTrips_WithBrightnessAndHold()
    {
        var a = PixelAnimation.Blank(2, fps: 3);
        a.Frames[0].Apply(new[] { new PixelEdit { X = 0, Y = 0, Color = Pink }, new PixelEdit { X = 89, Y = 9, Color = Pink, Brightness = 30 } });
        a.Frames[1].Hold = 4;

        var text = a.ToPaletteJson();
        var back = PixelAnimation.FromPaletteJson(JsonNode.Parse(text.ToJsonString())!.AsObject());

        Assert.Equal(3, back.Fps);
        Assert.Equal(4, back.Frames[1].Hold);
        Assert.Equal(Pixel.Lit(Pink), back.Frames[0][0, 0]);
        Assert.Equal(Pixel.Lit(Pink, 30), back.Frames[0][89, 9]);
        Assert.False(back.Frames[0][1, 0].On);
        Assert.Contains("#F0508C@30", text.ToJsonString());
    }

    [Fact]
    public void PaletteForm_ManyStyles_UsesTwoCharacterKeys()
    {
        var a = PixelAnimation.Blank();
        for (int i = 0; i < 200; i++) a.Frames[0][i % 90, i / 90] = Pixel.Lit(new Rgb(i, 255 - i, 40));
        var text = a.ToPaletteJson();
        Assert.Equal(180, text["frames"]![0]!["rows"]![0]!.GetValue<string>().Length);
        var back = PixelAnimation.FromPaletteJson(JsonNode.Parse(text.ToJsonString())!.AsObject());
        Assert.Equal(a.Frames[0][17, 1], back.Frames[0][17, 1]);
    }

    [Theory]
    [InlineData("""{"frames":[{"rows":["..."]}]}""", "has 1 rows; it needs exactly 10")]
    [InlineData("""{"palette":{"p":"#FF0000"},"frames":[["p","","","","","","","","",""]]}""", "rows[0] is 1 characters; it needs 90")]
    [InlineData("""{"palette":{".":"#FF0000"},"frames":[]}""", "reserved")]
    [InlineData("""{"palette":{"p":"pink"},"frames":[]}""", "is not a colour")]
    [InlineData("""{"palette":{"p":"#FF0000@150"},"frames":[]}""", "must be 0–100")]
    [InlineData("""{"fps":9,"frames":[{"rows":[]}]}""", "needs exactly 10")]
    public void PaletteForm_ErrorsSayWhereAndWhy(string json, string expected)
    {
        var ex = Assert.Throws<PixelFormatException>(() => PixelAnimation.FromPaletteJson(JsonNode.Parse(json)!.AsObject()));
        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void PaletteForm_UnknownKey_NamesTheColumn()
    {
        string row = new string('.', 41) + "q" + new string('.', 48);
        string json = $$"""{"palette":{"p":"#FF0000"},"frames":[["{{row}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}","{{new string('.', 90)}}"]]}""";
        var ex = Assert.Throws<PixelFormatException>(() => PixelAnimation.FromPaletteJson(JsonNode.Parse(json)!.AsObject()));
        Assert.Contains("rows[0] column 41", ex.Message);
    }

    [Fact]
    public void FileJson_PlaysInTheApp_AndKeepsTheEditableForm()
    {
        var a = PixelAnimation.Blank(2, fps: 2);
        a.Frames[0].Apply(new[] { new PixelEdit { X = 65, Y = 4, Color = Pink, Brightness = 50 } });
        a.Frames[0].Hold = 3;
        string json = a.ToFileJson();

        var played = FrameAnimationLoader.Load(json);
        Assert.Equal(4, played.Count);                          // 3 (held) + 1
        int o = (4 * Matrix900.MatrixWidth + 65) * 3;
        Assert.Equal(new byte[] { 120, 40, 70 }, played.DeviceFrames[0][o..(o + 3)]);

        var back = PixelAnimation.FromFileJson(json);
        Assert.Equal(Pixel.Lit(Pink, 50), back.Frames[0][65, 4]);
        Assert.Equal(3, back.Frames[0].Hold);
        Assert.Equal(SceneKind.Animation, SceneLibrary.Detect(json));
    }

    [Fact]
    public void FileJson_PlainFramesFile_RepeatsBecomeHolds()
    {
        var a = PixelAnimation.Blank(1, fps: 1);
        a.Frames[0].Apply(new[] { new PixelEdit { X = 0, Y = 0, Color = Pink } });
        a.Frames[0].Hold = 5;
        var root = JsonNode.Parse(a.ToFileJson())!.AsObject();
        root.Remove("pixels");                                    // as an imported file would be

        var back = PixelAnimation.FromFileJson(root.ToJsonString());
        Assert.Single(back.Frames);
        Assert.Equal(5, back.Frames[0].Hold);
        Assert.Equal(Pixel.Lit(Pink), back.Frames[0][0, 0]);
    }

    [Fact]
    public void Diagnose_FlagsFaintGlow_AndOnButBlack()
    {
        var a = PixelAnimation.Blank();
        a.Frames[0].Apply(new[]
        {
            new PixelEdit { X = 1, Y = 1, Color = Rgb.FromHex("#0A0514") },
            new PixelEdit { X = 2, Y = 1, Color = Pink, Brightness = 0 },
        });
        var notes = a.Diagnose();
        Assert.Contains(notes, n => n.Contains("glow faintly") && n.Contains("NOT dark"));
        Assert.Contains(notes, n => n.Contains("send #000000"));

        a.Fps = 4.5;
        Assert.Contains(a.Diagnose(), n => n.Contains("stutter"));
    }

    [Fact]
    public void LedPicture_IsAPngOfTheRightSize()
    {
        var frames = new[] { new byte[Matrix900.FrameSize], new byte[Matrix900.FrameSize] };
        byte[] png = LedPicture.Render(frames);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
        int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        Assert.Equal(10 * 2 + 90 * 8 + 22, width);
        Assert.Equal(10 * 2 + 2 * 80 + 8, height);
    }

    [Fact]
    public async Task ControlChannel_RoundTrip_AndNoListenerTimesOut()
    {
        string pipe = "openlinq-test-" + System.Guid.NewGuid().ToString("N");
        using (var server = new ControlServer(r => Task.FromResult(ControlChannel.Ok(new JsonObject { ["echo"] = r["op"]!.DeepClone() })), pipe))
        {
            server.Start();
            var answer = await ControlChannel.SendAsync(new JsonObject { ["op"] = "status" }, 3000, pipe);
            Assert.True(answer["ok"]!.GetValue<bool>());
            Assert.Equal("status", answer["echo"]!.GetValue<string>());
        }
        await Assert.ThrowsAsync<System.TimeoutException>(() =>
            ControlChannel.SendAsync(new JsonObject { ["op"] = "status" }, 200, "openlinq-test-nobody-" + System.Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public void Library_SaveAnimation_ReplacesTheSameName()
    {
        string folder = Path.Combine(Path.GetTempPath(), "openlinq-lib-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            var lib = new SceneLibrary(folder);
            var first = lib.SaveAnimation("海浪", PixelAnimation.Blank().ToFileJson());
            var second = lib.SaveAnimation("海浪", PixelAnimation.Blank(2).ToFileJson());
            Assert.Equal(first.Path, second.Path);
            Assert.Single(lib.Entries());
            Assert.Equal(2, FrameAnimationLoader.Load(File.ReadAllText(second.Path!)).Count);
            Assert.Throws<FrameAnimationLoader.AnimationFormatException>(() => lib.SaveAnimation("壞掉", "{\"layout\":{},\"frames\":[]}"));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
