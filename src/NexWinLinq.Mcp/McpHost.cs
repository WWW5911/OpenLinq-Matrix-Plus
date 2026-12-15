using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.Mcp;

/// <summary>
/// "OpenLinqMatrixPlus.exe --mcp": the MCP server on stdio. It never opens the strip itself;
/// it designs, previews and saves, and asks the running app (started if needed) to show things.
/// </summary>
public static class McpHost
{
    public const string Argument = "--mcp";

    /// <param name="startApp">Starts the app in the background (tray runner); false if it could not.</param>
    /// <param name="createMetrics">Opens the sensor reader, only if get_metrics / a preview needs it.</param>
    public static async Task<int> RunAsync(string[] args, Func<bool> startApp, Func<ISystemMetricsProvider> createMetrics)
    {
        L.Use(AppSettingsStore.Load().Language);     // scene names as the user sees them in the app
        var tools = new DesignTools(new AppLink(startApp), createMetrics).Build();

        if (args.Contains("--list-tools"))
        {
            foreach (var t in tools.ListSchema())
                Console.Error.WriteLine($"  {t!["name"]}: {t["description"]}");
            return 0;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        try { await new McpServer(tools).RunAsync(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        return 0;
    }
}
