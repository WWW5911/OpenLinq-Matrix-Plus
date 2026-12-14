# OpenLinq Matrix Plus

Windows control software for the **Phanteks Matrix900** 90×10 RGB display, built
with **.NET 9 + Avalonia**. A port of the Linux `NexTuxLinq` project, with a
八重櫻 (yae-zakura) themed GUI, full renderer, a free-layout editor, system
monitoring, portable JSON profiles, and an MCP server so an AI can drive the
panel.

Settings, the last scene and 我的畫面 are kept in `%LOCALAPPDATA%\OpenLinqMatrixPlus`
(moved over automatically from the earlier `NexWinLinq` folder). The source
projects and namespaces keep their original `NexWinLinq.*` names.

## Projects

| Project | What it is |
|---------|------------|
| `src/NexWinLinq.Core` | Protocol, HID transport, renderer, widgets, compositor, profiles, `DisplayController`. No UI. |
| `src/NexWinLinq.Platform.Windows` | System metrics (LibreHardwareMonitor + OS). |
| `src/NexWinLinq.App` | Avalonia GUI (繁體中文): main screen, 設計工作室, settings; also the `--background` tray mode. |
| `src/NexWinLinq.Background` | The lightweight tray runner (Win32 tray, no UI framework, ~10 MB). |
| `src/NexWinLinq.Mcp` | `openlinq-mcp`, a stdio MCP server exposing the panel to an AI. |
| `tools/NexWinLinq.Probe` | Safe hardware CLI (`detect`, `brightness`, `color`, `text`, `blank`). |
| `tests/NexWinLinq.Core.Tests` | xUnit tests (serializer, widgets, scenes, library, sessions). |

## Build & run

```sh
dotnet build NexWinLinq.sln -c Release
dotnet run --project src/NexWinLinq.App         # the GUI
dotnet test tests/NexWinLinq.Core.Tests          # tests
# the program is   src/NexWinLinq.App/bin/Release/net9.0/OpenLinqMatrixPlus.exe
dotnet run --project src/NexWinLinq.App -- --selftest   # headless view-tree smoke test
dotnet run --project src/NexWinLinq.App -- --screenshot shots   # render every screen off-screen to PNGs
```

`--selftest` and `--screenshot` run sandboxed: no device, no settings or
library writes.

> The GUI app and the MCP server both open the single Matrix900 HID device, so
> **run only one at a time**.

## Features

Built for someone who has never used it — no jargon, no "apply" buttons:

- **Main screen** — pick a card (時鐘, 日期, 文字, 純色, 系統監控, 櫻花動畫, your
  own designs, 全黑) and it is on the strip at once; adjust it on the right and
  every change is live. One preview drawn as the real 60- and 30-column strips;
  brightness slider; plain-language help (e.g. why Chinese text cannot show,
  why temperatures read "--"); guidance when the strip is not found. A
  **除錯資訊** panel at the bottom keeps the debugging details.
- **設計工作室** — click to add blocks, drag to move and resize on the real strips;
  blocks never overlap; templates; undo/redo; 放到燈條上試試 and 儲存到我的畫面.
- **我的畫面** — one 匯入 for any design or animation file; rename, share, delete.
- **Background** — closing can hand the strip to a ~10 MB tray runner
  (remembered choice); the tray menu switches scenes; optional start with Windows.
- **System monitoring** — CPU/GPU load & temperature, memory, fan (temperatures
  and fan usually need the app run elevated).
- **Profiles** — portable schema-v2 JSON, shared with the Linux version. See
  [docs/profile-format.md](docs/profile-format.md) and `samples/`.
- **Animations** — per-pixel frame sequences, played on the strip at a
  stable rate (the panel freezes if pushed too fast). See
  [docs/animation-format.md](docs/animation-format.md) and `samples/sakura_frames.json`.
- **MCP server** — see [docs/mcp-server.md](docs/mcp-server.md).

## Hardware note

Reliable Matrix900 updates on Windows use the official app's transport:
a persistent connection, an async input receiver for acknowledgements,
device-flow-controlled chunk upload, then an activation report to commit. Smooth
per-frame host animation is **not** what the panel is designed for; it updates
slowly and may increase wear, so animated effects are opt-in and flagged.
