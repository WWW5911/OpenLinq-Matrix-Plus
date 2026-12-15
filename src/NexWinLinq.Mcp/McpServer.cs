using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexWinLinq.Mcp;

/// <summary>
/// A minimal Model Context Protocol server over stdio: newline-delimited
/// JSON-RPC 2.0, one message per line. stdout carries protocol traffic only;
/// all diagnostics go to stderr. Implemented by hand (no SDK dependency) so it
/// stays small and verifiable.
/// </summary>
public sealed class McpServer
{
    public const string ServerName = "openlinq-matrix-plus";
    /// <summary>The release version, from Directory.Build.props.</summary>
    public static readonly string ServerVersion =
        typeof(McpServer).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    private const string DefaultProtocolVersion = "2024-11-05";

    private readonly ToolRegistry _tools;

    public McpServer(ToolRegistry tools) => _tools = tools;

    public async Task RunAsync(CancellationToken ct)
    {
        using var stdin = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        await using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false };

        Log("OpenLinq Matrix Plus MCP server ready (stdio).");
        while (!ct.IsCancellationRequested)
        {
            string? line = await stdin.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null) break;                 // stdin closed
            line = line.Trim();
            if (line.Length == 0) continue;

            JsonNode? request;
            try { request = JsonNode.Parse(line); }
            catch (JsonException ex)
            {
                await WriteAsync(stdout, Error(null, -32700, $"Parse error: {ex.Message}")).ConfigureAwait(false);
                continue;
            }
            if (request is not JsonObject obj)
            {
                await WriteAsync(stdout, Error(null, -32600, "Invalid request.")).ConfigureAwait(false);
                continue;
            }

            JsonNode? response = await DispatchAsync(obj).ConfigureAwait(false);
            if (response is not null) await WriteAsync(stdout, response).ConfigureAwait(false);
        }
        Log("stdin closed; shutting down.");
    }

    private async Task<JsonNode?> DispatchAsync(JsonObject request)
    {
        string? method = (request["method"] as JsonValue)?.GetValue<string>();
        JsonNode? id = request["id"];                 // null => notification
        bool isNotification = !request.ContainsKey("id");

        try
        {
            switch (method)
            {
                case "initialize":
                    return Result(id, Initialize(request["params"] as JsonObject));
                case "notifications/initialized":
                case "notifications/cancelled":
                    return null;                       // no response for notifications
                case "ping":
                    return Result(id, new JsonObject());
                case "tools/list":
                    return Result(id, new JsonObject { ["tools"] = _tools.ListSchema() });
                case "tools/call":
                    return await CallToolAsync(id, request["params"] as JsonObject).ConfigureAwait(false);
                default:
                    if (isNotification) return null;
                    return Error(id, -32601, $"Method not found: {method}");
            }
        }
        catch (Exception ex)
        {
            Log($"dispatch error on '{method}': {ex}");
            if (isNotification) return null;
            return Error(id, -32603, $"Internal error: {ex.Message}");
        }
    }

    private static JsonObject Initialize(JsonObject? @params)
    {
        string protocol = (@params?["protocolVersion"] as JsonValue)?.GetValue<string>() ?? DefaultProtocolVersion;
        return new JsonObject
        {
            ["protocolVersion"] = protocol,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = ServerVersion },
            ["instructions"] =
                DesignTools.Instructions,
        };
    }

    private async Task<JsonNode> CallToolAsync(JsonNode? id, JsonObject? @params)
    {
        string? name = (@params?["name"] as JsonValue)?.GetValue<string>();
        var args = @params?["arguments"] as JsonObject ?? new JsonObject();
        if (name is null) return Error(id, -32602, "tools/call requires a 'name'.");
        if (!_tools.TryGet(name, out var tool)) return Error(id, -32602, $"Unknown tool: {name}");

        try
        {
            var output = await tool!.InvokeAsync(args).ConfigureAwait(false);
            return Result(id, ToolContent(output, isError: false));
        }
        catch (Exception ex)
        {
            Log($"tool '{name}' failed: {ex.Message}");
            return Result(id, ToolContent(new ToolOutput($"Error: {ex.Message}"), isError: true));
        }
    }

    private static JsonObject ToolContent(ToolOutput output, bool isError)
    {
        var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = output.Text } };
        if (output.Png is { } png)
            content.Add(new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(png), ["mimeType"] = "image/png" });
        return new JsonObject { ["content"] = content, ["isError"] = isError };
    }

    // ---- JSON-RPC envelope helpers ---------------------------------------

    private static JsonObject Result(JsonNode? id, JsonNode result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["result"] = result,
    };

    private static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    private static async Task WriteAsync(StreamWriter stdout, JsonNode message)
    {
        await stdout.WriteAsync(message.ToJsonString()).ConfigureAwait(false);
        await stdout.WriteAsync('\n').ConfigureAwait(false);
        await stdout.FlushAsync().ConfigureAwait(false);
    }

    internal static void Log(string message) => Console.Error.WriteLine($"[openlinq-mcp] {message}");
}
