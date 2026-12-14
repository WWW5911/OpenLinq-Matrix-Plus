using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Runtime;
using NexWinLinq.Mcp;
using NexWinLinq.Platform.Windows;

// Diagnostics go to stderr; stdout is reserved for the MCP protocol stream.
if (args.Contains("--help") || args.Contains("-h"))
{
    Console.Error.WriteLine("openlinq-mcp (OpenLinq Matrix Plus) — Model Context Protocol server for the Phanteks Matrix900.");
    Console.Error.WriteLine("Speaks newline-delimited JSON-RPC 2.0 over stdio. Point an MCP client at this executable.");
    Console.Error.WriteLine("  --list-tools   Print the advertised tool names and exit.");
    return 0;
}

ISystemMetricsProvider metrics;
try { metrics = new WindowsSystemMetricsProvider(); }
catch { metrics = NullSystemMetricsProvider.Instance; }
using var metricsOwner = metrics;

using var display = new DisplayController(metrics: metrics);
var tools = DisplayTools.Build(display);

if (args.Contains("--list-tools"))
{
    foreach (var t in tools.ListSchema())
        Console.Error.WriteLine($"  {t!["name"]}: {t["description"]}");
    return 0;
}

var server = new McpServer(tools);
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    await server.RunAsync(cts.Token);
}
catch (OperationCanceledException) { /* normal shutdown */ }

return 0;
