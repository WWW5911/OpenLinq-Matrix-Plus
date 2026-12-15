using System.Text.Json;
using System.Text.Json.Serialization;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Runtime;

/// <summary>What happens when the window's close button is pressed.</summary>
public enum CloseAction { Ask, Background, Exit }

/// <summary>The person's preferences and the scene they last chose. Read by both the GUI and the tray runner.</summary>
public sealed record AppSettings
{
    public CloseAction CloseAction { get; init; } = CloseAction.Ask;

    /// <summary>Interface language; Auto follows the Windows display language.</summary>
    public AppLanguage Language { get; init; } = AppLanguage.Auto;

    /// <summary>Start the tray runner at sign-in, so the panel comes back after a reboot.</summary>
    public bool StartWithWindows { get; init; } = true;

    /// <summary>
    /// 允許 AI 控制燈條: an AI assistant connected through the MCP may put designs on the strip.
    /// Off until the person switches it on in the AI 設計 window.
    /// </summary>
    public bool AllowAiControl { get; init; }

    public WeekdayLanguage WeekdayLanguage { get; init; } = WeekdayLanguage.English;

    /// <summary>Last brightness the person set (1–100), or null if never touched.</summary>
    public int? Brightness { get; init; }

    public SceneSelection Scene { get; init; } = new();
}

/// <summary>Reads and writes <see cref="AppSettings"/> as JSON in <see cref="AppInfo.DataDirectory"/>.</summary>
public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string DefaultPath => Path.Combine(AppInfo.DataDirectory, "settings.json");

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
