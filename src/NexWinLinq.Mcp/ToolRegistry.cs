using System.Text.Json.Nodes;

namespace NexWinLinq.Mcp;

/// <summary>What a tool returns: text, and optionally a picture (PNG) for the AI to look at.</summary>
public sealed record ToolOutput(string Text, byte[]? Png = null)
{
    public static implicit operator ToolOutput(string text) => new(text);
}

/// <summary>One MCP tool: its advertised schema and its handler.</summary>
public sealed class ToolDefinition
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required JsonObject InputSchema { get; init; }
    public required Func<JsonObject, Task<ToolOutput>> Handler { get; init; }

    public Task<ToolOutput> InvokeAsync(JsonObject args) => Handler(args);
}

/// <summary>Holds the tool set and renders the <c>tools/list</c> payload.</summary>
public sealed class ToolRegistry
{
    private readonly Dictionary<string, ToolDefinition> _tools = new(StringComparer.Ordinal);
    private readonly List<ToolDefinition> _order = new();

    public void Add(ToolDefinition tool)
    {
        _tools[tool.Name] = tool;
        _order.Add(tool);
    }

    public bool TryGet(string name, out ToolDefinition? tool) => _tools.TryGetValue(name, out tool);

    public JsonArray ListSchema()
    {
        var arr = new JsonArray();
        foreach (var t in _order)
        {
            arr.Add(new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["inputSchema"] = t.InputSchema.DeepClone(),
            });
        }
        return arr;
    }
}
