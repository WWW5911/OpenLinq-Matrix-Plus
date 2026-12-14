using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Rendering.Animation;

namespace NexWinLinq.Core.Runtime;

/// <summary>
/// Plays a <see cref="FrameAnimation"/> on a timer: each tick advances one frame,
/// raises <see cref="FrameReady"/> (for preview) and, when playing to the device,
/// submits it to the <see cref="DeviceWorker"/>. The tick interval IS the cadence —
/// when driving the panel it is <see cref="DeviceIntervalMs"/> (the device-safe
/// rate, since the Matrix900 must settle between full-image commits); preview-only
/// playback runs at the animation's own frame rate. Supports Play/Pause/Resume/Stop.
///
/// The caller is responsible for pausing the <see cref="SceneRunner"/> while an
/// animation plays to the device, so the two do not both drive the panel.
/// </summary>
public sealed class AnimationPlayer : IDisposable
{
    private readonly DeviceWorker _worker;
    private readonly Timer _timer;
    private readonly object _gate = new();

    private FrameAnimation? _animation;
    private bool _toDevice;
    private int _index;
    private bool _disposed;

    /// <summary>
    /// Time between frames when playing to the device. The Matrix900 commits a
    /// full image with a set-image handshake and must settle before the next
    /// commit; pushing back-to-back freezes it on the first frame (the same
    /// too-fast failure as the host rainbow). ~1000 ms (1 fps) is well within the
    /// reliable range verified on hardware; every frame is shown in order.
    /// </summary>
    public int DeviceIntervalMs { get; set; } = 1000;

    /// <summary>Timer interval (ms) for a device render rate. 0 fps means "hold": a very long interval.</summary>
    public static int IntervalForFps(double fps)
        => fps > 0 ? Math.Max(1, (int)Math.Round(1000.0 / fps)) : 60_000;

    public AnimationPlayer(DeviceWorker worker)
    {
        _worker = worker;
        _timer = new Timer(_ => Tick(advance: true), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Raised (off the UI thread) with each device frame as it is shown.</summary>
    public event Action<byte[]>? FrameReady;

    public bool IsPlaying { get; private set; }

    /// <summary>True when playback is held on the current frame (paused, not stopped).</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Index of the frame currently shown (or held, when paused).</summary>
    public int CurrentIndex { get { lock (_gate) return _index; } }

    public void Play(FrameAnimation animation, bool toDevice, int startIndex = 0)
    {
        if (animation.Count == 0) return;
        int interval;
        lock (_gate)
        {
            _animation = animation;
            _toDevice = toDevice;
            _index = ((startIndex % animation.Count) + animation.Count) % animation.Count;
            IsPlaying = true;
            IsPaused = false;
            // When driving the panel, step at the device-safe cadence (every frame
            // in order). Preview-only playback runs at the animation's own speed.
            interval = toDevice ? Math.Max(1, DeviceIntervalMs) : animation.FrameIntervalMs;
        }
        Tick(advance: false);                      // show the first frame at once
        _timer.Change(interval, interval);
    }

    /// <summary>
    /// Hold playback on the current frame: stop advancing and stop pushing new
    /// frames, but keep the animation loaded so <see cref="Resume"/> can continue.
    /// The panel keeps showing the last frame (nothing new is sent).
    /// </summary>
    public void Pause()
    {
        lock (_gate)
        {
            if (_animation is null || !IsPlaying) return;
            IsPlaying = false;
            IsPaused = true;
        }
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Continue a paused animation from the frame it was holding.</summary>
    public void Resume()
    {
        int interval;
        FrameAnimation? animation;
        lock (_gate)
        {
            if (_animation is null || !IsPaused) return;
            animation = _animation;
            IsPlaying = true;
            IsPaused = false;
            interval = _toDevice ? Math.Max(1, DeviceIntervalMs) : animation.FrameIntervalMs;
        }
        _timer.Change(interval, interval);
    }

    public void Stop()
    {
        lock (_gate)
        {
            IsPlaying = false;
            IsPaused = false;
            _animation = null;
        }
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    private void Tick(bool advance)
    {
        FrameAnimation animation;
        int index;
        bool toDevice;
        lock (_gate)
        {
            if (_disposed || !IsPlaying || _animation is null) return;
            animation = _animation;
            if (advance) _index = (_index + 1) % animation.Count;
            index = _index;
            toDevice = _toDevice;
        }

        // The timer interval is the cadence, so every tick shows one frame; when
        // driving the panel that cadence is the device-safe interval (see Play).
        var frame = animation.DeviceFrames[index];
        try { FrameReady?.Invoke(frame); } catch { /* observers must not break playback */ }
        if (toDevice)
        {
            try { _worker.SubmitFrame(frame); } catch { /* worker not accepting yet */ }
        }
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; IsPlaying = false; _animation = null; }
        _timer.Dispose();
    }
}
