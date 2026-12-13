using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Rendering.Animation;

namespace NexWinLinq.Core.Runtime;

/// <summary>
/// Plays a <see cref="FrameAnimation"/>: raises <see cref="FrameReady"/> for every
/// frame (for preview) and, when playing to the device, submits each frame to the
/// <see cref="DeviceWorker"/>. The worker keeps only the latest pending frame, so
/// if the panel cannot commit fast enough the animation simply drops intermediate
/// frames on the device (preview stays smooth) rather than backing up — this is
/// the deliberate cap on the experimental host-pushed path.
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

    public AnimationPlayer(DeviceWorker worker)
    {
        _worker = worker;
        _timer = new Timer(_ => Tick(advance: true), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Raised (off the UI thread) with each device frame as it is shown.</summary>
    public event Action<byte[]>? FrameReady;

    public bool IsPlaying { get; private set; }

    public void Play(FrameAnimation animation, bool toDevice)
    {
        if (animation.Count == 0) return;
        lock (_gate)
        {
            _animation = animation;
            _toDevice = toDevice;
            _index = 0;
            IsPlaying = true;
        }
        Tick(advance: false);                      // show the first frame at once
        _timer.Change(animation.FrameIntervalMs, animation.FrameIntervalMs);
    }

    public void Stop()
    {
        lock (_gate)
        {
            IsPlaying = false;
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
