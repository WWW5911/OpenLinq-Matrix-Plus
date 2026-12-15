# Profile format (schema v2)

An OpenLinq Matrix Plus profile is JSON describing one scene on the 90×10 panel. It is
what the GUI's **Import/Export**, the MCP `show_design`/`preview_design`/`get_status` tools, and
`ProfileSerializer` all read and write.

## Shape

```json
{
  "schema": 2,
  "brightness": 60,
  "canvas": { "width": 90, "height": 10, "backgroundColor": "#000000" },
  "effect": { "type": "none" },
  "regions": [
    {
      "id": "clock",
      "name": "optional label",
      "x": 0, "y": 0, "width": 90, "height": 10,
      "enabled": true,
      "backgroundColor": null,
      "widget": { "type": "clock", "format": "hour24", "color": "#F2A3C3" }
    }
  ]
}
```

- `brightness` (optional) — 1–100, applied on import.
- `effect` — `{ "type": "none" }` or
  `{ "type": "foregroundRainbow", "direction": "rearToFront|frontToRear", "speed": 0.0–2.0 }`.
  The rainbow is **experimental** (host-pushed, ~1 fps, possible extra wear).
- Regions must fit inside the canvas and must not overlap; `id` is required.
- Coordinates are logical (x=0 is the physical front); the renderer mirrors to
  device orientation automatically.

## Black is not the same as off

On the strip, **`#000000` is the only color that switches an LED off**. Every other
color lights it, however dark: a near-black such as `#0A0514` looks black on a
monitor but shows as a faint glow on the strip. Use exactly `#000000` for an unlit
background or gaps, and a dim color only when a faint glow is wanted.

## Widgets

| `type` | Fields |
|--------|--------|
| `blank` | — |
| `staticText` | `content`, `color`, `horizontalAlignment` (start/center/end), `verticalAlignment` (top/center/bottom), `font`, `uppercase`, `overflow` (error/truncate/clip) |
| `clock` | `format` (hour24/hour12), `showSeconds`, `blinkSeparator`, `timeZone`, `color`, alignment, `font` |
| `date` | `format` (dayMonthFullYear/dayMonthShortYear/dayMonth/weekdayDayMonth), `timeZone`, `color`, alignment, `font`, `overflow` |
| `scrollingText` | `content`, `color`, `font`, `verticalAlignment`, `uppercase`, `speed` (px/s), `gap` — host-animated marquee |
| `systemMetric` | `metric`, `label`, `showUnit`, `decimals`, `color`, `font`, alignment, `overflow` — a sensor as text |
| `metricBar` | `metric`, `min`, `max`, `color`, `trackColor`, `reversed` — a sensor as a horizontal bar |
| `builtInIcon` | `icon` (blossom/cpu/gpu/thermometer/fan/memory/heart), `color`, alignment |

`metric` is one of `cpuLoad`, `cpuTemp`, `gpuLoad`, `gpuTemp`, `memoryUsed`, `fanRpm`.
`font` is one of `auto`, `3x5`, `3x7`, `5x7`, `4x9`, `5x9`, `5x10`.

System metrics are sampled on the host (LibreHardwareMonitor + OS). Temperatures
and fan speed usually require the app to run elevated; otherwise they read `--`.

All widget fields except `type` are optional and fall back to sensible defaults.
Unknown widget types or enum values are rejected with a precise error.
