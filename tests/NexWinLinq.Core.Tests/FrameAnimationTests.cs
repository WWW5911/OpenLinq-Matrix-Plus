using System.IO;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Runtime;
using Xunit;

namespace NexWinLinq.Core.Tests;

public class FrameAnimationTests
{
    [Fact]
    public void Load_AssemblesTwoPanelsIntoOneFrame()
    {
        // panelA = left 2 cols red, panelB = right 88 cols blue (sum = 90).
        string json = BuildJson(wA: 2, wB: 88, aHex: "#FF0000", bHex: "#0000FF", fps: 12);
        var anim = FrameAnimationLoader.Load(json);

        Assert.Equal(12, anim.Fps);
        Assert.Single(anim.DeviceFrames);
        var frame = anim.DeviceFrames[0];
        Assert.Equal(Matrix900.FrameSize, frame.Length);

        // Row 0: col 0 and 1 red; col 2 blue.
        Assert.Equal((255, 0, 0), PixelAt(frame, 0, 0));
        Assert.Equal((255, 0, 0), PixelAt(frame, 1, 0));
        Assert.Equal((0, 0, 255), PixelAt(frame, 2, 0));
        Assert.Equal((0, 0, 255), PixelAt(frame, 89, 9));
    }

    [Fact]
    public void Mirror_ReversesColumns()
    {
        string json = BuildJson(wA: 2, wB: 88, aHex: "#FF0000", bHex: "#0000FF", fps: 12);
        var mirrored = FrameAnimationLoader.Load(json).MirroredHorizontally();
        var frame = mirrored.DeviceFrames[0];
        // After mirroring, the two red columns are now on the right edge.
        Assert.Equal((255, 0, 0), PixelAt(frame, 89, 0));
        Assert.Equal((255, 0, 0), PixelAt(frame, 88, 0));
        Assert.Equal((0, 0, 255), PixelAt(frame, 0, 0));
    }

    [Fact]
    public void Load_RejectsWrongWidthSum()
    {
        string json = BuildJson(wA: 10, wB: 10, aHex: "#000000", bHex: "#000000", fps: 10); // 20 != 90
        Assert.Throws<FrameAnimationLoader.AnimationFormatException>(() => FrameAnimationLoader.Load(json));
    }

    [Fact]
    public void Load_RealSakuraSample_Parses()
    {
        string? path = FindSample("sakura_frames.json");
        if (path is null) return; // sample not present in this checkout
        var anim = FrameAnimationLoader.Load(File.ReadAllText(path));
        Assert.Equal(48, anim.Count);
        Assert.All(anim.DeviceFrames, f => Assert.Equal(Matrix900.FrameSize, f.Length));
        Assert.True(anim.Fps > 0);
        // At least one frame has a lit pixel.
        Assert.Contains(anim.DeviceFrames, f => System.Array.Exists(f, b => b != 0));
    }

    [Fact]
    public void DarkPixelsOff_SwitchesNearBlackOff_AndKeepsTheRest()
    {
        string json = BuildJson(wA: 45, wB: 45, aHex: "#0E0616", bHex: "#250F1E", fps: 1);
        var anim = FrameAnimationLoader.Load(json).WithDarkPixelsOff();
        byte[] f = anim.DeviceFrames[0];
        // #0E0616 (brightest channel 22) is background: off. #250F1E (37) is artwork: kept.
        int lit = 0, off = 0;
        for (int i = 0; i < f.Length; i += 3)
        {
            var px = (f[i], f[i + 1], f[i + 2]);
            if (px == (0, 0, 0)) off++;
            else { Assert.Equal((0x25, 0x0F, 0x1E), px); lit++; }
        }
        Assert.Equal(450, off);
        Assert.Equal(450, lit);
    }

    [Fact]
    public void DarkPixelsOff_SakuraBackgroundIsFullyOff_ArtworkUntouched()
    {
        string? path = FindSample("sakura_frames.json");
        if (path is null) return;
        var raw = FrameAnimationLoader.Load(File.ReadAllText(path));
        var dark = raw.WithDarkPixelsOff();
        int switchedOff = 0;
        for (int n = 0; n < raw.Count; n++)
        {
            byte[] a = raw.DeviceFrames[n], b = dark.DeviceFrames[n];
            for (int i = 0; i < a.Length; i += 3)
            {
                int max = Math.Max(a[i], Math.Max(a[i + 1], a[i + 2]));
                if (max <= FrameAnimation.DarkCutoff)
                {
                    Assert.True(b[i] == 0 && b[i + 1] == 0 && b[i + 2] == 0);
                    if (max > 0) switchedOff++;
                }
                else Assert.True(a[i] == b[i] && a[i + 1] == b[i + 1] && a[i + 2] == b[i + 2]);
            }
        }
        // The near-black gradient is most of the picture (about 82% of all pixels).
        Assert.True(switchedOff > raw.Count * Matrix900.MatrixWidth * Matrix900.MatrixHeight * 3 / 4);
    }

    [Fact]
    public void BundledDarkSakura_IsTheOriginalWithItsBackgroundOff()
    {
        string? original = FindSample("sakura_frames.json"), dark = FindSample("sakura_frames_dark.json");
        if (original is null || dark is null) return;
        var expected = FrameAnimationLoader.Load(File.ReadAllText(original)).WithDarkPixelsOff();
        var actual = FrameAnimationLoader.Load(File.ReadAllText(dark));
        Assert.Equal(expected.Fps, actual.Fps);
        Assert.Equal(expected.Count, actual.Count);
        for (int n = 0; n < expected.Count; n++)
            Assert.Equal(expected.DeviceFrames[n], actual.DeviceFrames[n]);
    }

    [Fact]
    public void Catalog_ListsBothSakuraVersions_WithDistinctNames()
    {
        string folder = Path.Combine(Path.GetTempPath(), "openlinq-anim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "sakura_frames.json"), "{}");
            File.WriteAllText(Path.Combine(folder, "sakura_frames_dark.json"), "{}");
            var sakura = SceneCatalog.BuiltInEntries(folder).Where(e => e.Kind == SceneKind.Animation).ToList();
            Assert.Equal(2, sakura.Count);
            Assert.Equal("櫻花動畫", sakura[0].Title);
            Assert.Equal("櫻花動畫・背景關燈", sakura[1].Title);
            Assert.NotEqual(sakura[0].Subtitle, sakura[1].Subtitle);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Player_EmitsFirstFrameImmediately_WithoutDevice()
    {
        string json = BuildJson(wA: 2, wB: 88, aHex: "#FF0000", bHex: "#0000FF", fps: 12);
        var anim = FrameAnimationLoader.Load(json);
        using var worker = new DeviceWorker(() => System.Array.Empty<Matrix900DeviceHandle>());
        using var player = new AnimationPlayer(worker);

        byte[]? first = null;
        player.FrameReady += f => first ??= f;
        player.Play(anim, toDevice: false);   // first frame is emitted synchronously
        player.Stop();

        Assert.NotNull(first);
        Assert.True(player.IsPlaying == false);
        Assert.Equal((255, 0, 0), PixelAt(first!, 0, 0));
    }

    // ---- helpers ----------------------------------------------------------

    private static (int R, int G, int B) PixelAt(byte[] frame, int x, int y)
    {
        int o = (y * Matrix900.MatrixWidth + x) * Matrix900.RgbChannels;
        return (frame[o], frame[o + 1], frame[o + 2]);
    }

    private static string BuildJson(int wA, int wB, string aHex, string bHex, double fps)
    {
        string RowOf(int w, string hex) => "[" + string.Join(",", System.Linq.Enumerable.Repeat($"\"{hex}\"", w)) + "]";
        string Panel(int w, string hex) => "[" + string.Join(",", System.Linq.Enumerable.Repeat(RowOf(w, hex), 10)) + "]";
        return $$"""
        {
          "layout": { "panelA": [{{wA}}, 10], "panelB": [{{wB}}, 10], "fps": {{fps}} },
          "frames": [ { "panelA": {{Panel(wA, aHex)}}, "panelB": {{Panel(wB, bHex)}} } ]
        }
        """;
    }

    private static string? FindSample(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "samples", name);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
