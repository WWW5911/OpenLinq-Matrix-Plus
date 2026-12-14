using NexWinLinq.Core;
using Xunit;

namespace NexWinLinq.Core.Tests;

public sealed class AppInfoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "olmp-migrate-" + Guid.NewGuid().ToString("N"));
    private string Legacy => Path.Combine(_root, "NexWinLinq");
    private string Current => Path.Combine(_root, "OpenLinqMatrixPlus");

    public AppInfoTests()
    {
        Directory.CreateDirectory(Path.Combine(Legacy, "Library"));
        File.WriteAllText(Path.Combine(Legacy, "settings.json"), "{\"scene\":1}");
        File.WriteAllText(Path.Combine(Legacy, "Library", "mine.nexprofile.json"), "{}");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void Migrate_MovesTheOldFolderWithEverythingInIt()
    {
        AppInfo.MigrateLegacy(Legacy, Current);

        Assert.False(Directory.Exists(Legacy));
        Assert.Equal("{\"scene\":1}", File.ReadAllText(Path.Combine(Current, "settings.json")));
        Assert.True(File.Exists(Path.Combine(Current, "Library", "mine.nexprofile.json")));
    }

    [Fact]
    public void Migrate_NeverTouchesAnExistingNewFolder()
    {
        Directory.CreateDirectory(Current);
        File.WriteAllText(Path.Combine(Current, "settings.json"), "new");

        AppInfo.MigrateLegacy(Legacy, Current);

        Assert.Equal("new", File.ReadAllText(Path.Combine(Current, "settings.json")));
        Assert.False(File.Exists(Path.Combine(Current, "Library", "mine.nexprofile.json")));
        Assert.True(Directory.Exists(Legacy));
    }

    [Fact]
    public void Migrate_CopiesWhenAFileIsStillOpen()
    {
        // e.g. an old tray runner still holding session.json
        using var held = new FileStream(Path.Combine(Legacy, "session.json"), FileMode.Create, FileAccess.ReadWrite, FileShare.Read);

        AppInfo.MigrateLegacy(Legacy, Current);

        Assert.True(File.Exists(Path.Combine(Current, "settings.json")));
        Assert.True(File.Exists(Path.Combine(Current, "session.json")));
        Assert.True(File.Exists(Path.Combine(Current, "Library", "mine.nexprofile.json")));
    }

    [Fact]
    public void Migrate_NothingToDoWithoutAnOldFolder()
    {
        Directory.Delete(Legacy, recursive: true);
        AppInfo.MigrateLegacy(Legacy, Current);
        Assert.False(Directory.Exists(Current));
    }
}
