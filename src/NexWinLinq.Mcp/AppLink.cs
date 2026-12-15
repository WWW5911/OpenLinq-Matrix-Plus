using System.Text.Json.Nodes;
using NexWinLinq.Core;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.Mcp;

/// <summary>
/// The MCP's line to the running app, which alone drives the strip. When neither the window
/// nor the tray runner is running, it starts the tray runner (if the person allows AI control)
/// and waits for it to answer.
/// </summary>
public sealed class AppLink
{
    public static string NotAllowed => ControlChannel.NotAllowed;

    private readonly Func<bool> _startApp;
    private readonly Func<bool> _aiAllowed;
    private readonly string? _pipeName;

    /// <param name="startApp">Starts the app in the background; false when it could not be started.</param>
    /// <param name="aiAllowed">Whether the person allows AI control (default: from the settings file).</param>
    /// <param name="pipeName">Only for tests: a private pipe instead of the app's.</param>
    public AppLink(Func<bool> startApp, Func<bool>? aiAllowed = null, string? pipeName = null)
    {
        _startApp = startApp;
        _aiAllowed = aiAllowed ?? (() => AppSettingsStore.Load().AllowAiControl);
        _pipeName = pipeName;
    }

    public bool AiAllowed => _aiAllowed();

    /// <summary>Ask the app, without starting it: null when it is not running.</summary>
    public async Task<JsonObject?> TryAskAsync(JsonObject request)
    {
        try { return await ControlChannel.SendAsync(request, 700, _pipeName).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
        catch (IOException) { return null; }
    }

    /// <summary>Send a request, starting the app if needed. Throws with a readable message on failure.</summary>
    public async Task<JsonObject> SendAsync(JsonObject request)
    {
        var answer = await TryAskAsync(request).ConfigureAwait(false);
        if (answer is null)
        {
            if (!_aiAllowed()) throw new InvalidOperationException(NotAllowed);
            if (!_startApp()) throw new InvalidOperationException($"{AppInfo.Name} is not running and could not be started.");
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (answer is null && DateTime.UtcNow < deadline)
            {
                await Task.Delay(400).ConfigureAwait(false);
                answer = await TryAskAsync(request).ConfigureAwait(false);
            }
            if (answer is null) throw new InvalidOperationException($"{AppInfo.Name} was started but did not answer in time; try again.");
        }
        if (answer["ok"]?.GetValue<bool>() != true)
            throw new InvalidOperationException(answer["error"]?.GetValue<string>() ?? "the app refused the request.");
        return answer;
    }
}
