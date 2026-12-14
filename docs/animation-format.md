# Per-pixel animation format

Besides widget profiles, OpenLinq Matrix Plus can import a **per-pixel animation**: a
sequence of fully-painted 90×10 frames. Use it for authored/custom animations
(the kind an AI or an art tool produces) rather than live widgets.

## Shape

```json
{
  "layout": { "panelA": [60, 10], "panelB": [30, 10], "fps": 14.29 },
  "frames": [
    {
      "panelA": [ ["#RRGGBB", ...60 cells...], ...10 rows... ],
      "panelB": [ ["#RRGGBB", ...30 cells...], ...10 rows... ]
    }
  ]
}
```

- The canvas is split into two horizontal panels, `panelA` (left columns) then
  `panelB` (right columns). Their widths must sum to **90** and both must be
  **10** rows tall. (`[60, 10] + [30, 10]` is the usual split.)
- Each cell is an `#RRGGBB` string.
- `fps` is the authored frame rate (the GUI preview runs at this rate).

## Playback and the hardware caveat

Playing an animation is **host-pushed per-frame streaming** — the experimental
path. The Matrix900 commits each frame over USB in ~150 ms, so it cannot sustain
a high frame rate: on the device playback is capped (frames are dropped to the
latest), while the GUI **preview plays at full speed**. Prolonged playback means
steady USB traffic and may increase wear, so it is opt-in:

1. **Import frames…** to load the file (preview shows frame 0).
2. **Play** to animate the preview. Tick **Play on panel** to also drive the
   device.
3. If the panel shows the animation reversed left↔right, press **Mirror**.

`samples/sakura_frames.json` is an example (48 frames, ~14 fps).
