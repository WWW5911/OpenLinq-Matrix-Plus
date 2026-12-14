using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;

namespace NexWinLinq.Core.Runtime;

/// <summary>
/// "我的畫面": the person's own designs and imported animations, kept as JSON files
/// in one folder. There is a single import: the file's kind (a design or an
/// animation) is recognised from its content, so a beginner never has to know
/// which button handles which format.
/// </summary>
public sealed class SceneLibrary
{
    public const string DesignSubtitle = "我的設計";
    public const string AnimationSubtitle = "我的動畫";

    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexWinLinq", "Library");

    public SceneLibrary(string? folder = null) => Folder = folder ?? DefaultFolder;

    public string Folder { get; }

    /// <summary>A file that cannot become a library item; the message is meant for the person.</summary>
    public sealed class ImportException : Exception
    {
        public ImportException(string message) : base(message) { }
    }

    /// <summary>Everything in the library, oldest first (the order things were added).</summary>
    public IReadOnlyList<SceneEntry> Entries()
    {
        if (!Directory.Exists(Folder)) return Array.Empty<SceneEntry>();
        var entries = new List<SceneEntry>();
        foreach (var file in Directory.GetFiles(Folder, "*.json").OrderBy(File.GetCreationTimeUtc).ThenBy(f => f))
        {
            SceneKind? kind;
            try { kind = Detect(File.ReadAllText(file)); }
            catch { continue; }
            if (kind is { } k) entries.Add(EntryFor(file, k));
        }
        return entries;
    }

    public bool Contains(string? path)
        => path is not null && string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),
            Path.GetFullPath(Folder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

    /// <summary>What a JSON text is, from its shape: a frames animation or a schema-v2 design.</summary>
    public static SceneKind? Detect(string json)
    {
        if (json.Contains("\"frames\"") && json.Contains("\"layout\"")) return SceneKind.Animation;
        if (json.Contains("\"regions\"")) return SceneKind.Design;
        return null;
    }

    /// <summary>Copy a design or animation file into the library, after checking it really loads.</summary>
    public SceneEntry Import(string sourcePath)
    {
        string text;
        try { text = File.ReadAllText(sourcePath); }
        catch { throw new ImportException("讀不到這個檔案。"); }

        var kind = Detect(text) ?? throw new ImportException("這個檔案不是 NexWinLinq 的畫面或動畫。");
        try
        {
            if (kind == SceneKind.Animation) FrameAnimationLoader.Load(text);
            else ProfileSerializer.Deserialize(text);
        }
        catch (Exception ex)
        {
            throw new ImportException($"檔案內容有問題，無法使用。（{ex.Message}）");
        }

        Directory.CreateDirectory(Folder);
        string target = UniquePath(DisplayName(sourcePath));
        File.Copy(sourcePath, target);
        return EntryFor(target, kind);
    }

    /// <summary>Save a design under a name; with <paramref name="replacing"/>, overwrite that item instead.</summary>
    public SceneEntry SaveDesign(string name, ProfileConfigV2 profile, string? replacing = null)
    {
        Directory.CreateDirectory(Folder);
        string target = replacing is not null && Contains(replacing) ? replacing : UniquePath(name);
        File.WriteAllText(target, ProfileSerializer.Serialize(profile));
        return EntryFor(target, SceneKind.Design);
    }

    public SceneEntry Rename(SceneEntry entry, string newName)
    {
        if (entry.Path is null || !Contains(entry.Path)) throw new ImportException("只能重新命名「我的畫面」裡的項目。");
        string clean = Clean(newName);
        if (string.Equals(clean, DisplayName(entry.Path), StringComparison.Ordinal)) return entry;
        string target = UniquePath(clean);
        File.Move(entry.Path, target);
        return EntryFor(target, entry.Kind);
    }

    public void Delete(SceneEntry entry)
    {
        if (entry.Path is null || !Contains(entry.Path)) throw new ImportException("只能刪除「我的畫面」裡的項目。");
        File.Delete(entry.Path);
    }

    // ---- helpers ------------------------------------------------------------------

    private static SceneEntry EntryFor(string file, SceneKind kind) => kind == SceneKind.Animation
        ? new SceneEntry(kind, SceneCatalog.AnimationTitle(file), AnimationSubtitle, file)
        : new SceneEntry(kind, DisplayName(file), DesignSubtitle, file);

    /// <summary>A file's name for people: without ".json" and the old ".nexprofile" suffix.</summary>
    public static string DisplayName(string file)
    {
        string stem = Path.GetFileNameWithoutExtension(file);
        return stem.EndsWith(".nexprofile", StringComparison.OrdinalIgnoreCase) ? stem[..^".nexprofile".Length] : stem;
    }

    private static string Clean(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.');
        return name.Length == 0 ? "我的設計" : name;
    }

    private string UniquePath(string name)
    {
        string clean = Clean(name);
        string path = Path.Combine(Folder, clean + ".json");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"{clean} ({i}).json");
        return path;
    }
}
