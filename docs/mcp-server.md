# OpenLinq Matrix Plus MCP server

`openlinq-mcp` is a [Model Context Protocol](https://modelcontextprotocol.io)
server that lets an AI assistant (e.g. Claude) drive the Phanteks Matrix900
panel directly. It speaks newline-delimited JSON-RPC 2.0 over **stdio**.

## Build / run

`openlinq-mcp.exe` ships next to `OpenLinqMatrixPlus.exe` in every
[release](https://github.com/WWW5911/OpenLinq-Matrix-Plus/releases/latest) zip.
To build it yourself:

```sh
dotnet build src/NexWinLinq.Mcp -c Release
# the executable is   src/NexWinLinq.Mcp/bin/Release/net9.0/openlinq-mcp.exe
openlinq-mcp --list-tools     # inspect the advertised tools
```

The server owns the device through the same `DisplayController` the GUI uses.
**Do not run the desktop app and the MCP server at the same time** — both open
the single Matrix900 HID device and would fight over it. Run one or the other.

## Register with an MCP client

Claude Desktop (`claude_desktop_config.json`) or any MCP client:

```json
{
  "mcpServers": {
    "openlinq-matrix-plus": {
      "command": "C:\\path\\to\\openlinq-mcp.exe"
    }
  }
}
```

## Black is not the same as off

On the strip, **`#000000` is the only color that switches an LED off**. Every other
color lights it, however dark: a near-black such as `#0A0514` looks black on a
monitor but shows as a faint glow on the strip. Use exactly `#000000` for an unlit
background or gaps, and a dim color only when a faint glow is wanted.

The built-in sakura animation comes in both versions, so the difference can be seen:
**櫻花動畫** keeps its original near-black background (it glows faintly), and
**櫻花動畫・背景關燈** has that background switched off.

## Tools

| Tool | Purpose |
|------|---------|
| `get_status` | Connection, active scene, brightness, upload counters. |
| `get_profile` | Current scene as schema-v2 JSON (save or edit, then re-apply). |
| `get_metrics` | Live sensors: CPU/GPU load & temp, memory %, fan rpm (null = unavailable). |
| `set_brightness` | `percent` 1–100. |
| `show_clock` | `format` (hour24/hour12), `showSeconds`, `color`. |
| `show_date` | `format`, `color`. |
| `show_text` | `text`, `color`, `align`. |
| `show_metric` | `metric`, `label`, `color` — a metric as text ("CPU 42%"). |
| `show_metric_bar` | `metric`, `color` — a metric as a horizontal bar. |
| `show_scrolling_text` | `text`, `color`, `speed` — host-animated marquee. |
| `show_icon` | `icon` (blossom/cpu/gpu/thermometer/fan/memory/heart), `color`. |
| `show_solid_color` | `color` (#RRGGBB). |
| `show_blank` | All pixels off. |
| `set_rainbow` | `enabled`, `speed` — **experimental**, host-pushed, ~1 fps, may increase wear. |
| `apply_profile` | A full schema-v2 `profile` object: canvas + regions + effect. |

Temperature and fan sensors generally require the server to run **elevated**;
without elevation those values come back null and widgets show `--`.

`apply_profile` accepts the same JSON the GUI imports/exports and the
`get_profile` tool returns, so a round-trip (inspect → edit → apply) is lossless.
See [profile-format.md](profile-format.md) for the schema.
