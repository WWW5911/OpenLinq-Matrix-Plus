# Designing with an AI assistant (MCP)

OpenLinq Matrix Plus includes a [Model Context Protocol](https://modelcontextprotocol.io)
server, so an AI assistant such as Claude can design light animations from a plain
description: it draws them pixel by pixel, checks a picture of the result, and puts
them on the strip. Everything it makes is saved in 我的畫面 (My scenes), where you can
pick it again like any other scene.

## Connect

Open the app and click **AI 設計** (AI design) at the top. There you:

1. Turn on **允許 AI 控制燈條** (Allow AI to control the strip). While it is off, the AI
   can still design and look at previews, but it cannot change the strip.
2. Connect your assistant:
   - **Claude Desktop:** click **加入 Claude Desktop**, then quit Claude Desktop completely
     and open it again. The app adds one entry to `claude_desktop_config.json` and keeps
     the rest of the file (the previous version is saved as `….before-openlinq`).
   - **Claude Code:** copy the command shown and run it once in a terminal:
     `claude mcp add --scope user openlinq-matrix-plus -- "C:\…\OpenLinqMatrixPlus.exe" --mcp`
   - **Any other MCP client:** copy the JSON settings shown, which start
     `OpenLinqMatrixPlus.exe --mcp` over stdio.

The settings point at where the app is now; if you move its folder, connect it again.

## How it works

The MCP server is the app itself, started by the assistant with `--mcp`. It never
opens the strip: the running app — its window, or the tray icon in the background — is
the only thing that drives it, so the two can never fight over the device. The MCP
designs and previews on its own and sends finished work to the app over a local pipe
that only your Windows user can open. If the app is not running and AI control is
allowed, the MCP starts it in the background. Whatever the AI does shows up in the app's
main screen and in the AI 設計 window.

## Black is not the same as off

On the strip, **an LED that is off is the only thing that gives no light**. Every
colour lights it, however dark: a near-black such as `#0A0514` looks black on a monitor
but shows as a faint glow on the strip. The pixel model therefore keeps the two apart —
each pixel is either *off*, or *on* with a colour and its own brightness — and the AI
is told this rule when it connects, in every colour setting, and in notes on its designs.

The built-in sakura animation comes in both versions, so the difference can be seen:
**櫻花動畫** keeps its original near-black background (it glows faintly), and
**櫻花動畫・背景關燈** has that background switched off.

## Tools

| Tool | What it does |
|------|--------------|
| `design_guide` | The strip's size and two pieces (x 0–59 and 60–89 with a gap), black vs. off, how LEDs differ from a screen, speed limits, and the text format. |
| `create_animation` | Start a design under a name: from text frames, blank frames, or a copy of an existing animation (`copy_from`). |
| `edit_pixels` | Set single pixels or rectangles in chosen frames: colour, brightness 0–100 %, on/off (off keeps the colour for later). |
| `edit_frames` | Duplicate, insert, delete or move frames; set how long a frame holds; set the speed. |
| `write_frames` | Write whole frames as text into a design. |
| `get_animation` | Any design as text, to read exact pixels before editing. |
| `preview_animation` | A picture of frames as they look on the strip: off LEDs are tiny grey marks, dim pixels show as the faint glow they really are. |
| `show_animation` | Save to 我的畫面 under the design's name and play it. Showing again updates it. |
| `preview_design` / `show_design` | The same for widget layouts (schema-v2 profiles: clocks, dates, sensors, text). |
| `show_text`, `show_clock`, `show_date`, `show_solid_color`, `show_blank`, `show_scrolling_text`, `show_icon`, `show_metric`, `show_metric_bar` | Quick live scenes. |
| `list_scenes` / `show_scene` | Everything the user can pick in the app, and switching to it. |
| `get_status` | What is showing, connection, brightness, whether AI control is allowed. |
| `set_brightness` | The strip's master brightness. |
| `get_metrics` | Current sensor readings. |

### Text frames

```json
{"fps": 2,
 "palette": {"p": "#F0508C", "d": "#F0508C@30", "w": "#FFFFFF"},
 "frames": [ {"rows": ["<90 characters>", "… 10 rows"], "hold": 1} ]}
```

One character per pixel, `.` is an LED that is off, `#RRGGBB@NN` is a colour at NN %
brightness. `hold` keeps a frame on screen for several steps. Errors name the frame,
row and column. The strip shows 0.2–4.5 frames per second and is reliable up to 4.0.

### Saved files

A design is saved as the app's ordinary animation file (what the strip plays) with the
editable pixel form kept alongside under `"pixels"`, so it can be opened and changed
again later — by the AI, or by you.
