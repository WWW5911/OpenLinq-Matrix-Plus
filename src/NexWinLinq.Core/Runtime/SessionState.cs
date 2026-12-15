using System.Text.Json;
using System.Text.Json.Nodes;
using NexWinLinq.Core.Rendering.Scene;

namespace NexWinLinq.Core.Runtime;

public enum SessionMode { Profile, Animation }

/// <summary>An animation in progress: which file, how it was playing, and where it was.</summary>
public sealed record AnimationSession
{
    public required string Path { get; init; }
    public double Fps { get; init; } = 1.0;
    public bool Mirror { get; init; }
    public bool Paused { get; init; }
    public int FrameIndex { get; init; }
}

/// <summary>
/// What the panel is showing, captured so another process can carry on exactly
/// where this one stopped. The GUI writes it before handing the panel to the
/// lightweight background runner, and the runner writes it back before handing
/// the panel to the GUI.
/// </summary>
public sealed record SessionState
{
    public const int CurrentVersion = 1;

    /// <summary>
    /// Marks a session whose profile is an unsaved studio design. Stored in session.json,
    /// so it is an identifier and stays the same in every language (shown as
    /// L.T("Scene.CustomDesign")).
    /// </summary>
    public const string CustomDesignLabel = "自訂設計";

    public SessionMode Mode { get; init; } = SessionMode.Profile;

    /// <summary>A short human label (e.g. "Clock", a file name) for the tray tooltip.</summary>
    public string? Label { get; init; }

    /// <summary>Last brightness the user actually applied, or null to leave the panel as it is.</summary>
    public int? Brightness { get; init; }

    /// <summary>The scene. Also the fallback when an animation can no longer be loaded.</summary>
    public ProfileConfigV2? Profile { get; init; }

    public AnimationSession? Animation { get; init; }
}

/// <summary>Reads and writes <see cref="SessionState"/> as JSON under %LOCALAPPDATA%\NexWinLinq.</summary>
public static class SessionStore
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string DefaultPath => System.IO.Path.Combine(AppInfo.DataDirectory, "session.json");

    public static string Serialize(SessionState state)
    {
        var root = new JsonObject
        {
            ["version"] = SessionState.CurrentVersion,
            ["mode"] = state.Mode == SessionMode.Animation ? "animation" : "profile",
        };
        if (state.Label is not null) root["label"] = state.Label;
        if (state.Brightness is int b) root["brightness"] = b;
        if (state.Profile is not null) root["profile"] = JsonNode.Parse(ProfileSerializer.Serialize(state.Profile));
        if (state.Animation is { } a)
        {
            root["animation"] = new JsonObject
            {
                ["path"] = a.Path,
                ["fps"] = a.Fps,
                ["mirror"] = a.Mirror,
                ["paused"] = a.Paused,
                ["frameIndex"] = a.FrameIndex,
            };
        }
        return root.ToJsonString(Indented);
    }

    public static SessionState Deserialize(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject root)
            throw new FormatException("session must be a JSON object.");

        AnimationSession? animation = null;
        if (root["animation"] is JsonObject a && a["path"]?.GetValue<string>() is { Length: > 0 } path)
        {
            animation = new AnimationSession
            {
                Path = path,
                Fps = a["fps"]?.GetValue<double>() ?? 1.0,
                Mirror = a["mirror"]?.GetValue<bool>() ?? false,
                Paused = a["paused"]?.GetValue<bool>() ?? false,
                FrameIndex = a["frameIndex"]?.GetValue<int>() ?? 0,
            };
        }

        ProfileConfigV2? profile = root["profile"] is JsonObject p
            ? ProfileSerializer.Deserialize(p.ToJsonString())
            : null;

        return new SessionState
        {
            Mode = root["mode"]?.GetValue<string>() == "animation" && animation is not null
                ? SessionMode.Animation : SessionMode.Profile,
            Label = root["label"]?.GetValue<string>(),
            Brightness = root["brightness"]?.GetValue<int>(),
            Profile = profile,
            Animation = animation,
        };
    }

    /// <summary>Write atomically (temp file + replace) so a reader never sees a half-written file.</summary>
    public static void Save(SessionState state, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(state));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Load the saved session, or null if there is none or it cannot be read.</summary>
    public static SessionState? TryLoad(string? path = null)
    {
        path ??= DefaultPath;
        try { return File.Exists(path) ? Deserialize(File.ReadAllText(path)) : null; }
        catch { return null; }
    }
}
