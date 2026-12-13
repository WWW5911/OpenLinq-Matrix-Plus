# NexWinLinq MCP server

`nexwinlinq-mcp` is a [Model Context Protocol](https://modelcontextprotocol.io)
server that lets an AI assistant (e.g. Claude) drive the Phanteks Matrix900
panel directly. It speaks newline-delimited JSON-RPC 2.0 over **stdio**.

## Build / run

```sh
dotnet build src/NexWinLinq.Mcp -c Release
# the executable is   src/NexWinLinq.Mcp/bin/Release/net9.0/nexwinlinq-mcp.exe
nexwinlinq-mcp --list-tools     # inspect the advertised tools
```

The server owns the device through the same `DisplayController` the GUI uses.
**Do not run the desktop app and the MCP server at the same time** — both open
the single Matrix900 HID device and would fight over it. Run one or the other.

## Register with an MCP client

Claude Desktop (`claude_desktop_config.json`) or any MCP client:

```json
{
  "mcpServers": {
    "nexwinlinq": {
      "command": "C:\\path\\to\\nexwinlinq-mcp.exe"
    }
  }
}
```

## Tools

| Tool | Purpose |
|------|---------|
| `get_status` | Connection, active scene, brightness, upload counters. |
| `get_profile` | Current scene as schema-v2 JSON (save or edit, then re-apply). |
| `set_brightness` | `percent` 1–100. |
| `show_clock` | `format` (hour24/hour12), `showSeconds`, `color`. |
| `show_date` | `format`, `color`. |
| `show_text` | `text`, `color`, `align`. |
| `show_solid_color` | `color` (#RRGGBB). |
| `show_blank` | All pixels off. |
| `set_rainbow` | `enabled`, `speed` — **experimental**, host-pushed, ~1 fps, may increase wear. |
| `apply_profile` | A full schema-v2 `profile` object: canvas + regions + effect. |

`apply_profile` accepts the same JSON the GUI imports/exports and the
`get_profile` tool returns, so a round-trip (inspect → edit → apply) is lossless.
See [profile-format.md](profile-format.md) for the schema.
