<p align="center">
  <img src="docs/images/strip-sakura.gif" alt="The sakura animation playing on the strip" width="820">
</p>

<p align="center"><a href="README.zh-TW.md">繁體中文</a> ｜ <a href="README.zh-CN.md">简体中文</a> ｜ <b>English</b></p>

<h1 align="center">OpenLinq Matrix Plus</h1>

<p align="center">
  Windows control software for the <b>Phanteks Matrix900</b> case LED strip (90 × 10 RGB)<br>
  Sakura theme · English / 繁體中文 / 简体中文 interface · easy from the very first click
</p>

> [!NOTE]
> This is unofficial software and is not affiliated with Phanteks. The official software for the strip is Phanteks **NexLinq**. The two apps can't control the strip at the same time, so close NexLinq before using this one.

---

## What the strip can show

The Matrix900 is made of a **60-column** strip and a **30-column** strip with a physical gap between them. The pictures below are frames the app actually renders, drawn LED by LED.

| Scene | On the strip |
|-------|--------------|
| **Clock**: 24- or 12-hour, optional seconds | <img src="docs/images/strip-clock.png" width="520" alt="Clock"> |
| **Date**: several formats, weekdays in English or German | <img src="docs/images/strip-date.png" width="520" alt="Date"> |
| **Text**: English letters, digits and common symbols; scrolls when it's too long | <img src="docs/images/strip-text.png" width="520" alt="Text"> |
| **System monitor**: CPU / GPU usage and temperature, memory, fan speed | <img src="docs/images/strip-metrics.png" width="520" alt="System monitor"> |
| **Sakura animation**: built in, and you can import animations other people made | <img src="docs/images/strip-sakura.gif" width="520" alt="Sakura animation"> |

There is also **Solid color**, **All off** (turns the strip dark), and layouts you **design yourself** in the Design studio.

## Main screen: one click to switch

<img src="docs/images/en/screen-main.png" alt="Main screen" width="860">

- **Click a card and the strip shows it straight away.** There is no Apply button, and every adjustment on the right takes effect immediately.
- The preview at the top is exactly what the strip shows, with the 60- and 30-column strips drawn separately.
- Pick one of the common colors or any color you like; brightness is at the top right.
- **Debug info** at the bottom stays collapsed until you need it.

## It tells you while you type

<img src="docs/images/en/screen-text-hints.png" alt="Text hints" width="860">

The strip's font only has capital English letters, digits and a few symbols. When you type other characters, lowercase or a sentence that's too long, the app explains in plain words what will happen, and one click turns long text into scrolling text.

## Animation

<img src="docs/images/en/screen-animation.png" alt="Animation settings" width="860">

- **Pause** holds the current frame on the strip instead of jumping back to the clock.
- Playback speed goes from **0 to 4.5 frames per second**. Up to 4 is stable on the real hardware; above that the strip may stall now and then.
- Importing a scene or an animation someone shared is one button: the app works out what kind of file it is and adds it to My scenes.

## Design studio: lay it out by dragging

<img src="docs/images/en/screen-studio.png" alt="Design studio" width="860">

- Click a block on the left to add it: text, clock, date, scrolling text, system value, system bar, small icon.
- **Drag to move** and **drag the left or right edge to resize**, right on the strip. Blocks never overlap; they stop at their neighbors and snap to the boundary between the two strips.
- A block too narrow for its content is outlined in red, with the reason.
- Start from a template, **undo / redo** at any time, use **Try it on the strip** first, then **Save to My scenes** when you're happy.

## Close the window, keep the strip on

<table>
  <tr>
    <td width="50%"><img src="docs/images/en/screen-close-dialog.png" alt="The choice when closing"></td>
    <td width="50%"><img src="docs/images/en/screen-settings.png" alt="Settings"></td>
  </tr>
</table>

- When you close the window you can choose **Run in background**: a tiny background program takes over (about 10 MB of memory), and the strip keeps showing the current scene; animations keep playing.
- The sakura icon at the bottom right can pause, switch scenes or open the main window.
- By default it **runs in the background when Windows starts**, so after a restart the strip shows your last scene again. You can turn this off in Settings.
- **Interface language**: English, 繁體中文 or 简体中文. It follows the Windows display language by default, or you can pick one in Settings. Changing it reopens the window without interrupting the strip.

## If the strip isn't found

<img src="docs/images/en/screen-not-found.png" alt="Strip not found" width="860">

The app lists what to check: whether the USB cable is connected and whether the official NexLinq is still running. Once it's plugged in, there's no need to restart the app; it connects by itself.

---

## Install and run

Requires **Windows 10 / 11 (x64)**.

1. Download `OpenLinqMatrixPlus-<version>-win-x64.zip` from the [latest release](https://github.com/WWW5911/OpenLinq-Matrix-Plus/releases/latest).
2. Unzip it anywhere and run `OpenLinqMatrixPlus.exe`. Nothing else needs installing (.NET is included).

Windows SmartScreen may warn about an unsigned app the first time: choose *More info → Run anyway*.

<details>
<summary>Build from source</summary>

Install the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0), then:

```sh
dotnet build NexWinLinq.sln -c Release
```

and run `src/NexWinLinq.App/bin/Release/net9.0/OpenLinqMatrixPlus.exe`.

</details>

**Temperatures and fan speed** usually need administrator rights; without them they show "--". Settings has a button to reopen the app as administrator.

Settings, the last scene and My scenes are kept in `%LOCALAPPDATA%\OpenLinqMatrixPlus`.

## Let an AI design your lights

Click **AI 設計** (AI design) at the top of the app to connect Claude Desktop, Claude Code or any [MCP](https://modelcontextprotocol.io) assistant in one step. Then just describe what you want ("cherry blossom petals slowly falling, background fully off"): the AI draws the animation LED by LED, checks a preview picture, puts it on the strip and saves it in My scenes. It knows the strip's two pieces, that only an LED that is off gives no light, and which speeds run smoothly. See [docs/mcp-server.md](docs/mcp-server.md).

## File formats

- Scenes (layouts): [docs/profile-format.md](docs/profile-format.md), examples in `samples/`.
- Animations (per-pixel frames): [docs/animation-format.md](docs/animation-format.md), example `samples/sakura_frames.json`.

## Development

| Project | Contents |
|---------|----------|
| `src/NexWinLinq.Core` | Protocol, HID transport, rendering, widgets, layout composition, file formats, interface text. No UI. |
| `src/NexWinLinq.Platform.Windows` | System readings (CPU, GPU, memory, fans). |
| `src/NexWinLinq.App` | The app (Avalonia): main screen, Design studio, Settings. |
| `src/NexWinLinq.Background` | The small background program (Win32 tray, no UI framework). |
| `src/NexWinLinq.Mcp` | The MCP server for AI assistants (run as `OpenLinqMatrixPlus.exe --mcp`). |
| `tools/NexWinLinq.Probe` | A command-line tool for hardware tests. |
| `tests/NexWinLinq.Core.Tests` | Unit tests. |

The source projects and namespaces keep the internal name `NexWinLinq.*`. Interface text lives in three JSON files in `src/NexWinLinq.Core/Localization/Strings/` (`zh-Hant`, `zh-Hans`, `en`); new text needs the same key in all three, which the unit tests check.

```sh
dotnet test tests/NexWinLinq.Core.Tests                                # unit tests
dotnet run --project src/NexWinLinq.App -- --selftest                  # UI smoke test
dotnet run --project src/NexWinLinq.App -- --screenshot shots          # every screen as a PNG
dotnet run --project src/NexWinLinq.App -- --readme-images docs/images --lang en   # regenerate the README pictures
```

These three modes run sandboxed: they never touch the strip and never write your settings or My scenes. Add `--lang zh-Hant`, `--lang zh-Hans` or `--lang en` to choose the interface language. `--readme-images` puts window shots in `docs/images/<language>/` and the strip pictures in `docs/images/`, and writes every animation frame to `sakura-frames/`; ffmpeg turns those into the GIF (delete the folder afterwards):

```sh
ffmpeg -framerate 4 -i docs/images/sakura-frames/f%03d.png \
  -vf "split[a][b];[a]palettegen=max_colors=64:stats_mode=full[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" \
  -loop 0 docs/images/strip-sakura.gif
```

## Hardware notes

- The strip is updated the same way the official NexLinq does it: a persistent connection, a whole frame uploaded in chunks as the device acknowledges them, then a command that activates it.
- Each full frame takes a moment, so animations top out at 4.5 frames per second; pushed faster, the strip freezes on one frame.
- **Rainbow colors** keep updating the strip, so they're best used now and then.

---

Phanteks, Matrix900 and NexLinq are trademarks of Phanteks. This project is compatible third-party software.

