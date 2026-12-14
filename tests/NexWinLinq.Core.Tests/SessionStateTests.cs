using System.IO;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;
using Xunit;

namespace NexWinLinq.Core.Tests;

public class SessionStateTests
{
    [Fact]
    public void ProfileSession_RoundTrips()
    {
        var state = new SessionState
        {
            Mode = SessionMode.Profile,
            Label = "Clock",
            Brightness = 70,
            Profile = ScenePresets.Clock(color: "#F2A3C3"),
        };

        var back = SessionStore.Deserialize(SessionStore.Serialize(state));

        Assert.Equal(SessionMode.Profile, back.Mode);
        Assert.Equal("Clock", back.Label);
        Assert.Equal(70, back.Brightness);
        Assert.Null(back.Animation);
        var clock = Assert.IsType<ClockSettings>(Assert.Single(back.Profile!.Regions).Widget.Settings);
        Assert.Equal("#F2A3C3", clock.Color);
    }

    [Fact]
    public void AnimationSession_RoundTrips_WithFallbackScene()
    {
        var state = new SessionState
        {
            Mode = SessionMode.Animation,
            Label = "Text",
            Profile = ScenePresets.Text("HI"),
            Animation = new AnimationSession
            {
                Path = @"C:\anims\sakura_frames.json", Fps = 1.5, Mirror = true, Paused = true, FrameIndex = 17,
            },
        };

        var back = SessionStore.Deserialize(SessionStore.Serialize(state));

        Assert.Equal(SessionMode.Animation, back.Mode);
        Assert.Null(back.Brightness);                         // never applied -> not re-sent
        Assert.NotNull(back.Profile);                         // fallback scene survives
        var a = back.Animation!;
        Assert.Equal(@"C:\anims\sakura_frames.json", a.Path);
        Assert.Equal(1.5, a.Fps, 6);
        Assert.True(a.Mirror);
        Assert.True(a.Paused);
        Assert.Equal(17, a.FrameIndex);
    }

    [Fact]
    public void AnimationModeWithoutAnimation_FallsBackToProfile()
    {
        var back = SessionStore.Deserialize("""{ "version": 1, "mode": "animation" }""");
        Assert.Equal(SessionMode.Profile, back.Mode);
    }

    [Fact]
    public void SaveAndLoad_UsesAtomicFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nexwinlinq-session-{Guid.NewGuid():N}.json");
        try
        {
            SessionStore.Save(new SessionState { Label = "Blank", Profile = ScenePresets.Blank() }, path);
            Assert.False(File.Exists(path + ".tmp"));
            Assert.Equal("Blank", SessionStore.TryLoad(path)!.Label);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void TryLoad_ReturnsNullForMissingOrCorruptFiles()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nexwinlinq-session-{Guid.NewGuid():N}.json");
        Assert.Null(SessionStore.TryLoad(path));
        File.WriteAllText(path, "{ not json");
        try { Assert.Null(SessionStore.TryLoad(path)); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Player_ResumesAtGivenFrame_AndReportsIt()
    {
        // Three distinct one-colour frames so the shown frame is identifiable.
        var frames = new[] { Solid(10), Solid(20), Solid(30) };
        var animation = new FrameAnimation { Fps = 10, DeviceFrames = frames };
        using var worker = new DeviceWorker(() => System.Array.Empty<Matrix900DeviceHandle>());
        using var player = new AnimationPlayer(worker);

        byte[]? first = null;
        player.FrameReady += f => first ??= f;
        player.Play(animation, toDevice: false, startIndex: 2);   // first frame emitted synchronously
        player.Pause();

        Assert.Equal(30, first![0]);
        Assert.Equal(2, player.CurrentIndex);
        Assert.True(player.IsPaused);
    }

    [Theory]
    [InlineData(1.0, 1000)]
    [InlineData(2.0, 500)]
    [InlineData(1.5, 667)]
    [InlineData(0.0, 60_000)]
    public void IntervalForFps_MatchesRate(double fps, int expectedMs)
        => Assert.Equal(expectedMs, AnimationPlayer.IntervalForFps(fps));

    private static byte[] Solid(byte value)
    {
        var f = new byte[Matrix900.FrameSize];
        System.Array.Fill(f, value);
        return f;
    }
}
