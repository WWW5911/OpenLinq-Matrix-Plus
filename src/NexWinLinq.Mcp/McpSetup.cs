using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NexWinLinq.Mcp;

/// <summary>How an AI assistant starts this app's MCP server, in the forms each assistant wants.</summary>
public static class McpSetup
{
    public const string ServerName = "openlinq-matrix-plus";

    /// <summary>This executable: the MCP server is "OpenLinqMatrixPlus.exe --mcp".</summary>
    public static string Executable => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "OpenLinqMatrixPlus.exe");

    public static string ClaudeCodeCommand(string exe)
        => $"claude mcp add --scope user {ServerName} -- \"{exe}\" --mcp";

    public static JsonObject ServerEntry(string exe) => new()
    {
        ["command"] = exe,
        ["args"] = new JsonArray("--mcp"),
    };

    public static string ConfigJson(string exe)
        => new JsonObject { ["mcpServers"] = new JsonObject { [ServerName] = ServerEntry(exe) } }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true });
}

/// <summary>
/// Claude Desktop's claude_desktop_config.json: add this app's MCP server, keeping everything
/// else in the file as it is (a backup of the previous file is written next to it).
/// </summary>
public static class ClaudeDesktopConfig
{
    public enum State { NotInstalled, NotAdded, Added, AddedForAnotherCopy }

    /// <summary>Claude Desktop's settings folders that exist: the normal install, and the Store (MSIX) one.</summary>
    public static IReadOnlyList<string> Folders(string? appData = null, string? localAppData = null)
    {
        appData ??= Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        localAppData ??= Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folders = new List<string>();
        string normal = Path.Combine(appData, "Claude");
        if (Directory.Exists(normal)) folders.Add(normal);
        string packages = Path.Combine(localAppData, "Packages");
        if (Directory.Exists(packages))
        {
            foreach (var pkg in Directory.GetDirectories(packages, "Claude_*"))
            {
                string store = Path.Combine(pkg, "LocalCache", "Roaming", "Claude");
                if (Directory.Exists(store)) folders.Add(store);
            }
        }
        return folders;
    }

    public static State Check(string exe, IReadOnlyList<string>? folders = null)
    {
        folders ??= Folders();
        if (folders.Count == 0) return State.NotInstalled;
        var found = State.NotAdded;
        foreach (var folder in folders)
        {
            var entry = Read(Path.Combine(folder, FileName))?["mcpServers"]?[McpSetup.ServerName];
            if (entry is null) continue;
            string? command = entry["command"]?.GetValue<string>();
            if (string.Equals(command, exe, StringComparison.OrdinalIgnoreCase)) return State.Added;
            found = State.AddedForAnotherCopy;
        }
        return found;
    }

    /// <summary>Add (or point at this exe) the server entry in every Claude Desktop config. Returns the files written.</summary>
    public static IReadOnlyList<string> Add(string exe, IReadOnlyList<string>? folders = null)
    {
        folders ??= Folders();
        var written = new List<string>();
        foreach (var folder in folders)
        {
            string file = Path.Combine(folder, FileName);
            JsonObject root;
            if (File.Exists(file))
            {
                root = Read(file) ?? throw new InvalidDataException($"{file} is not valid JSON; it was left unchanged.");
                File.Copy(file, file + ".before-openlinq", overwrite: true);
            }
            else root = new JsonObject();

            if (root["mcpServers"] is not JsonObject servers)
            {
                servers = new JsonObject();
                root["mcpServers"] = servers;
            }
            servers[McpSetup.ServerName] = McpSetup.ServerEntry(exe);
            File.WriteAllText(file, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            written.Add(file);
        }
        return written;
    }

    private const string FileName = "claude_desktop_config.json";

    private static JsonObject? Read(string file)
    {
        try { return File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) as JsonObject : null; }
        catch (JsonException) { return null; }
    }
}
