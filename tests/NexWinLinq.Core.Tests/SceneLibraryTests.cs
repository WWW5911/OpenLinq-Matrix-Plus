using System.IO;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Runtime;
using Xunit;

namespace NexWinLinq.Core.Tests;

public sealed class SceneLibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"nexwinlinq-lib-{Guid.NewGuid():N}");
    private readonly SceneLibrary _library;

    public SceneLibraryTests()
    {
        Directory.CreateDirectory(_root);
        _library = new SceneLibrary(Path.Combine(_root, "Library"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string WriteSource(string name, string content)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static string DesignJson => ProfileSerializer.Serialize(ScenePresets.Text("HI"));

    private static string AnimationJson()
    {
        string row(int w) => "[" + string.Join(",", Enumerable.Repeat("\"#FF0000\"", w)) + "]";
        string panel(int w) => "[" + string.Join(",", Enumerable.Repeat(row(w), 10)) + "]";
        return $$"""{ "layout": { "panelA": [60, 10], "panelB": [30, 10], "fps": 5 }, "frames": [ { "panelA": {{panel(60)}}, "panelB": {{panel(30)}} } ] }""";
    }

    [Fact]
    public void Import_RecognisesDesignsAndAnimationsByContent()
    {
        var design = _library.Import(WriteSource("hello.nexprofile.json", DesignJson));
        var anim = _library.Import(WriteSource("sparkle.json", AnimationJson()));

        Assert.Equal(SceneKind.Design, design.Kind);
        Assert.Equal("hello", design.Title);                       // ".nexprofile" dropped for people
        Assert.Equal(SceneLibrary.DesignSubtitle, design.Subtitle);
        Assert.Equal(SceneKind.Animation, anim.Kind);
        Assert.Equal(SceneLibrary.AnimationSubtitle, anim.Subtitle);
        Assert.Equal(2, _library.Entries().Count);
        Assert.True(_library.Contains(design.Path));
    }

    [Fact]
    public void Import_RejectsFilesThatAreNeither_WithAPlainMessage()
    {
        var ex = Assert.Throws<SceneLibrary.ImportException>(() => _library.Import(WriteSource("notes.json", """{ "hello": 1 }""")));
        Assert.Contains("不是 OpenLinq Matrix Plus", ex.Message);
    }

    [Fact]
    public void Import_RejectsBrokenContent()
    {
        // Looks like a design (has "regions") but overlaps, so it would never render.
        string bad = """{ "schema": 2, "regions": [ { "id": "a", "x": 0, "y": 0, "width": 60, "height": 10, "widget": { "type": "blank" } }, { "id": "b", "x": 40, "y": 0, "width": 50, "height": 10, "widget": { "type": "blank" } } ] }""";
        Assert.Throws<SceneLibrary.ImportException>(() => _library.Import(WriteSource("bad.json", bad)));
    }

    [Fact]
    public void SameName_GetsANumber_RenameAndDeleteWork()
    {
        var first = _library.Import(WriteSource("clock.json", DesignJson));
        var second = _library.Import(WriteSource("clock.json", DesignJson));
        Assert.Equal("clock", first.Title);
        Assert.Equal("clock (2)", second.Title);

        var renamed = _library.Rename(second, "我的時鐘");
        Assert.Equal("我的時鐘", renamed.Title);
        Assert.False(File.Exists(second.Path));

        _library.Delete(renamed);
        Assert.Single(_library.Entries());
    }

    [Fact]
    public void SaveDesign_CanReplaceItself()
    {
        var saved = _library.SaveDesign("split", ScenePresets.Clock());
        var again = _library.SaveDesign("split", ScenePresets.Date(), replacing: saved.Path);
        Assert.Equal(saved.Path, again.Path);
        Assert.Single(_library.Entries());
        Assert.NotNull(SceneCatalog.Build(new SceneSelection { Kind = SceneKind.Design, Path = again.Path }));
    }

    [Fact]
    public void AllEntries_PutsTheLibraryBeforeBlank_AndFindPrefersTheExactFile()
    {
        string bundled = Path.Combine(_root, "Bundled");
        Directory.CreateDirectory(bundled);
        File.WriteAllText(Path.Combine(bundled, "sakura_frames.json"), AnimationJson());
        var imported = _library.Import(Path.Combine(bundled, "sakura_frames.json"));   // same file name as the bundled one

        var all = SceneCatalog.AllEntries(_library, bundled);
        Assert.Equal(SceneKind.Blank, all[^1].Kind);
        Assert.Equal(imported.Path, all[^2].Path);

        var found = SceneCatalog.Find(all, new SceneSelection { Kind = SceneKind.Animation, Path = imported.Path });
        Assert.Equal(imported.Path, found!.Path);       // not the bundled file of the same name
    }
}
