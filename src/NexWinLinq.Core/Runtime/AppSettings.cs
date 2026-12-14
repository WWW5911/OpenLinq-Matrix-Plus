using System.Text.Json;
using System.Text.Json.Serialization;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Runtime;

/// <summary>What happens when the window's close button is pressed.</summary>
public enum CloseAction { Ask, Background, Exit }

/// <summary>The person's preferences and the scene they last chose. Read by both the GUI and the tray runner.</summary>
public sealed record AppSettings
{
    public CloseAction CloseAction { get; init; } = CloseAction.Ask;

    /// <summary>Start the tray runner at sign-in, so the panel comes back after a reboot.</summary>
    public bool StartWithWindows { get; init; } = true;

    public WeekdayLanguage WeekdayLanguage { get; init; } = WeekdayLanguage.English;

    /// <summary>Upper bound of the animation speed slider; above ~2 fps the panel can stall.</summary>
    public double MaxAnimationFps { get; init; } = 2.0;

    /// <summary>Last brightness the person set (1–100), or null if never touched.</summary>
    public int? Brightness { get; init; }

    public SceneSelection Scene { get; init; } = new();
}

/// <summary>Reads and writes <see cref="AppSettings"/> as JSON under %LOCALAPPDATA%\NexWinLinq.</summary>
public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NexWinLinq", "settings.json");

    public static string Serialize(AppSettings settings) => JsonSerializer.Serialize(settings, Options);

    public static AppSettings Deserialize(string json)
        => JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();

    /// <summary>The saved settings, or defaults when there are none or they cannot be read.</summary>
    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try { return File.Exists(path) ? Deserialize(File.ReadAllText(path)) : new AppSettings(); }
        catch { return new AppSettings(); }
    }

    /// <summary>Write atomically (temp file + replace).</summary>
    public static void Save(AppSettings settings, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(settings));
        File.Move(temp, path, overwrite: true);
    }
}
