# NexWinLinq

Windows control software for the **Phanteks Matrix900** 90×10 RGB display, built
with **.NET 9 + Avalonia**. A port of the Linux `NexTuxLinq` project, with a
八重櫻 (yae-zakura) themed GUI, full renderer, a free-layout editor, system
monitoring, portable JSON profiles, and an MCP server so an AI can drive the
panel.

## Projects

| Project | What it is |
|---------|------------|
| `src/NexWinLinq.Core` | Protocol, HID transport, renderer, widgets, compositor, profiles, `DisplayController`. No UI. |
| `src/NexWinLinq.Platform.Windows` | System metrics (LibreHardwareMonitor + OS). |
| `src/NexWinLinq.App` | Avalonia GUI: Control + Editor tabs, live preview, brightness, import/export. |
| `src/NexWinLinq.Mcp` | `nexwinlinq-mcp`, a stdio MCP server exposing the panel to an AI. |
| `tools/NexWinLinq.Probe` | Safe hardware CLI (`detect`, `brightness`, `color`, `text`, `blank`). |
| `tests/NexWinLinq.Core.Tests` | xUnit tests (serializer, widgets). |

## Build & run

```sh
dotnet build NexWinLinq.sln -c Release
dotnet run --project src/NexWinLinq.App         # the GUI
dotnet test tests/NexWinLinq.Core.Tests          # tests
dotnet run --project src/NexWinLinq.App -- --selftest   # headless view-tree smoke test
```

> The GUI app and the MCP server both open the single Matrix900 HID device, so
> **run only one at a time**.

## Features

- **Control tab** — quick scenes (clock, date, text, solid color, blank),
  brightness, and an experimental host-pushed rainbow (off by default; see the
  warning in-app and in [docs/profile-format.md](docs/profile-format.md)).
- **Editor tab** — free layout: add regions anywhere on the 90×10 canvas, pick a
  widget per region (text, clock, date, scrolling text, system metric, metric
  bar, built-in icon), live-preview the composition, then Apply to the panel or
  Save/Load as JSON.
- **System monitoring** — CPU/GPU load & temperature, memory, fan (temperatures
  and fan usually need the app run elevated).
- **Profiles** — portable schema-v2 JSON, shared with the Linux version. See
  [docs/profile-format.md](docs/profile-format.md) and `samples/`.
- **Animations** — import authored per-pixel frame sequences and play them
  (preview at full speed; device playback opt-in and capped). See
  [docs/animation-format.md](docs/animation-format.md) and `samples/sakura_frames.json`.
- **MCP server** — see [docs/mcp-server.md](docs/mcp-server.md).

## Hardware note

Reliable Matrix900 updates on Windows use the official app's transport:
a persistent connection, an async input receiver for acknowledgements,
device-flow-controlled chunk upload, then an activation report to commit. Smooth
per-frame host animation is **not** what the panel is designed for; it updates
slowly and may increase wear, so animated effects are opt-in and flagged.
