using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Pixels;
using NexWinLinq.Core.Runtime;
using NexWinLinq.Mcp;
using Xunit;

namespace NexWinLinq.Core.Tests;

/// <summary>The MCP tools as an AI uses them, against a stand-in app on a private pipe and a temporary library.</summary>
public sealed class McpDesignToolsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "openlinq-mcp-" + Guid.NewGuid().ToString("N"));
    private readonly string _pipe = "openlinq-test-" + Guid.NewGuid().ToString("N");
    private readonly List<JsonObject> _received = new();
    private readonly ControlServer _app;
    private readonly ToolRegistry _tools;

    public McpDesignToolsTests()
    {
        _app = new ControlServer(r => { lock (_received) _received.Add(r); return Task.FromResult(ControlChannel.Ok()); }, _pipe);
        _app.Start();
        var link = new AppLink(startApp: () => false, aiAllowed: () => true, pipeName: _pipe);
        _tools = new DesignTools(link, () => NullSystemMetricsProvider.Instance,
            new SceneLibrary(Path.Combine(_folder, "Library")), Path.Combine(_folder, "Animations")).Build();
    }

    private Task<ToolOutput> Call(string tool, string argsJson)
    {
        Assert.True(_tools.TryGet(tool, out var t), tool);
        return t!.InvokeAsync(JsonNode.Parse(argsJson)!.AsObject());
    }

    private static string Rows(params string[] rows)
        => "[" + string.Join(",", rows.Select(r => "\"" + r + "\"")) + "]";

    private static string Line(string start = "", char fill = '.') => (start + new string(fill, 90))[..90];

    [Fact]
    public async Task Design_Edit_Preview_Show_EndToEnd()
    {
        var created = await Call("create_animation", $$"""
            {"name":"測試","fps":2,"palette":{"p":"#F0508C","d":"#F0508C@30"},
             "frames":[{"rows":{{Rows(Line("pp"), Line("dd"), Line(), Line(), Line(), Line(), Line(), Line(), Line(), Line())}},"hold":2},
                       {{Rows(Line(), Line(), Line(), Line(), Line(), Line(), Line(), Line(), Line(), Line("..p"))}}]}
            """);
        Assert.Contains("2 frame(s), 3 step(s) at 2 fps", created.Text);

        await Call("edit_pixels", """{"name":"測試","frames":"all","pixels":[{"x":60,"y":0,"x2":89,"y2":0,"color":"#00C0FF","brightness":50},{"x":0,"y":0,"on":false}]}""");

        var text = (await Call("get_animation", """{"name":"測試","frames":0}""")).Text;
        Assert.Contains("#00C0FF@50", text);
        Assert.Contains("\".p", text);                         // (0,0) switched off, (1,0) still pink

        var preview = await Call("preview_animation", """{"name":"測試"}""");
        Assert.NotNull(preview.Png);
        Assert.Contains("Frames shown, top to bottom: 0, 1", preview.Text);
        Assert.Empty(_received);                                 // nothing reached the strip yet

        var shown = await Call("show_animation", """{"name":"測試","fps":3}""");
        Assert.Contains("saved in 我的畫面", shown.Text);
        var request = Assert.Single(_received);
        Assert.Equal("show", request["op"]!.GetValue<string>());
        Assert.Equal("animation", request["kind"]!.GetValue<string>());
        Assert.Equal(3, request["fps"]!.GetValue<double>());
        string path = request["path"]!.GetValue<string>();
        Assert.Equal("測試.json", Path.GetFileName(path));
        Assert.Equal(3, FrameAnimationLoader.Load(File.ReadAllText(path)).Count);

        // A fresh session (no unsaved designs) can open the saved design again, exactly.
        var again = new DesignTools(new AppLink(() => false, () => true, _pipe), () => NullSystemMetricsProvider.Instance,
            new SceneLibrary(Path.Combine(_folder, "Library")), Path.Combine(_folder, "Animations")).Build();
        Assert.True(again.TryGet("get_animation", out var get));
        Assert.Contains("#00C0FF@50", (await get!.InvokeAsync(JsonNode.Parse("""{"name":"測試"}""")!.AsObject())).Text);
    }

    [Fact]
    public async Task NearBlackBackground_IsFlaggedToTheAi()
    {
        string bg = new('b', 90);
        var created = await Call("create_animation", $$"""
            {"name":"暗","palette":{"b":"#0A0514"},"frames":[{{Rows(bg, bg, bg, bg, bg, bg, bg, bg, bg, bg)}}]}
            """);
        Assert.Contains("glow faintly", created.Text);
        Assert.Contains("NOT dark", created.Text);
    }

    [Fact]
    public async Task EditFrames_DuplicateHoldMoveDelete()
    {
        await Call("create_animation", """{"name":"f","blank_frames":2}""");
        await Call("edit_pixels", """{"name":"f","frames":0,"pixels":[{"x":0,"y":0,"color":"#FF0000"}]}""");
        await Call("edit_frames", """{"name":"f","action":"duplicate","index":0,"count":2}""");
        await Call("edit_frames", """{"name":"f","action":"set_hold","index":3,"hold":4}""");
        var r = await Call("edit_frames", """{"name":"f","action":"move","index":3,"to":0}""");
        Assert.Contains("4 frame(s), 7 step(s)", r.Text);
        await Call("edit_frames", """{"name":"f","action":"delete","index":0}""");
        Assert.Contains("3 frame(s), 3 step(s)", (await Call("get_animation", """{"name":"f"}""")).Text);
        await Assert.ThrowsAsync<ArgumentException>(() => Call("edit_frames", """{"name":"f","action":"delete","index":0,"count":9}"""));
    }

    [Fact]
    public async Task MistakesComeBackAsPreciseErrors()
    {
        var bad = await Assert.ThrowsAsync<PixelFormatException>(() => Call("create_animation",
            $$"""{"name":"x","palette":{"p":"#FF0000"},"frames":[{{Rows(Line(), Line(), new string('.', 89), Line(), Line(), Line(), Line(), Line(), Line(), Line())}}]}"""));
        Assert.Contains("frames[0].rows[2] is 89 characters; it needs 90", bad.Message);

        await Call("create_animation", """{"name":"y","blank_frames":3}""");
        var which = await Assert.ThrowsAsync<ArgumentException>(() => Call("edit_pixels", """{"name":"y","pixels":[{"x":0,"y":0,"on":false}]}"""));
        Assert.Contains("say which frames", which.Message);

        var missing = await Assert.ThrowsAsync<ArgumentException>(() => Call("preview_animation", """{"name":"沒有這個"}"""));
        Assert.Contains("create_animation", missing.Message);
    }

    [Fact]
    public async Task CopyFrom_ABuiltInAnimation()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "Animations"));
        var src = PixelAnimation.Blank(1);
        src.Frames[0].Apply(new[] { new PixelEdit { X = 10, Y = 5, Color = Core.Rendering.Rgb.FromHex("#F0508C") } });
        File.WriteAllText(Path.Combine(_folder, "Animations", "sakura_frames_dark.json"), src.ToFileJson());

        var copy = await Call("create_animation", """{"name":"藍色櫻花","copy_from":"櫻花動畫・背景關燈"}""");
        Assert.Contains("1 lit pixel(s)", copy.Text);
        await Call("edit_pixels", """{"name":"藍色櫻花","pixels":[{"x":10,"y":5,"color":"#80C0FF"}]}""");
        Assert.Contains("#80C0FF", (await Call("get_animation", """{"name":"藍色櫻花"}""")).Text);
        // the built-in file is untouched
        Assert.Contains("#F0508C", File.ReadAllText(Path.Combine(_folder, "Animations", "sakura_frames_dark.json")));
    }

    [Fact]
    public async Task NotAllowed_AndAppNotRunning_TellsTheAiWhatTheUserMustDo()
    {
        var link = new AppLink(startApp: () => throw new InvalidOperationException("must not start"), aiAllowed: () => false,
            pipeName: "openlinq-test-nobody-" + Guid.NewGuid().ToString("N"));
        var tools = new DesignTools(link, () => NullSystemMetricsProvider.Instance, new SceneLibrary(Path.Combine(_folder, "L2"))).Build();
        Assert.True(tools.TryGet("show_blank", out var blank));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => blank!.InvokeAsync(new JsonObject()));
        Assert.Contains("允許 AI 控制燈條", ex.Message);

        Assert.True(tools.TryGet("get_status", out var status));
        Assert.Contains("not running", (await status!.InvokeAsync(new JsonObject())).Text);
    }

    [Fact]
    public async Task QuickTools_SendAProfile()
    {
        await Call("show_text", """{"text":"HELLO","color":"#F0508C"}""");
        var r = Assert.Single(_received);
        Assert.Equal("showProfile", r["op"]!.GetValue<string>());
        Assert.Contains("HELLO", r["profile"]!.ToJsonString());
    }

    [Fact]
    public void ClaudeDesktopConfig_AddsOurServer_KeepsTheRest()
    {
        string appData = Path.Combine(_folder, "Roaming"), local = Path.Combine(_folder, "Local");
        Assert.Equal(ClaudeDesktopConfig.State.NotInstalled, ClaudeDesktopConfig.Check("x.exe", ClaudeDesktopConfig.Folders(appData, local)));

        string claude = Path.Combine(appData, "Claude");
        Directory.CreateDirectory(claude);
        string file = Path.Combine(claude, "claude_desktop_config.json");
        File.WriteAllText(file, """{"preferences":{"theme":"dark"},"mcpServers":{"other":{"command":"o.exe"}}}""");
        var folders = ClaudeDesktopConfig.Folders(appData, local);
        Assert.Equal(ClaudeDesktopConfig.State.NotAdded, ClaudeDesktopConfig.Check(@"C:\a\OpenLinqMatrixPlus.exe", folders));

        ClaudeDesktopConfig.Add(@"C:\a\OpenLinqMatrixPlus.exe", folders);
        var root = JsonNode.Parse(File.ReadAllText(file))!;
        Assert.Equal("dark", root["preferences"]!["theme"]!.GetValue<string>());
        Assert.Equal("o.exe", root["mcpServers"]!["other"]!["command"]!.GetValue<string>());
        Assert.Equal("--mcp", root["mcpServers"]![McpSetup.ServerName]!["args"]![0]!.GetValue<string>());
        Assert.True(File.Exists(file + ".before-openlinq"));
        Assert.Equal(ClaudeDesktopConfig.State.Added, ClaudeDesktopConfig.Check(@"C:\a\OpenLinqMatrixPlus.exe", folders));
        Assert.Equal(ClaudeDesktopConfig.State.AddedForAnotherCopy, ClaudeDesktopConfig.Check(@"D:\b\OpenLinqMatrixPlus.exe", folders));

        Assert.Equal("claude mcp add --scope user openlinq-matrix-plus -- \"C:\\a\\OpenLinqMatrixPlus.exe\" --mcp",
            McpSetup.ClaudeCodeCommand(@"C:\a\OpenLinqMatrixPlus.exe"));
    }

    public void Dispose()
    {
        _app.Dispose();
        try { Directory.Delete(_folder, true); } catch { }
    }
}
