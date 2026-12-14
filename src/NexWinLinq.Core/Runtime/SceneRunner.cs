using System.Diagnostics;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Runtime;

/// <summary>
/// Owns the active scene profile and drives rendering at a cadence matched to
/// the content, submitting composed device frames to the <see cref="DeviceWorker"/>.
///
/// Low background footprint by design:
///  * Static content renders once; the timer then sleeps (no repeats).
///  * Time-only content (clock/date) ticks once per second.
///  * Animated content (moving rainbow) ticks at a capped FPS.
///  * The DeviceWorker suppresses duplicate frames, so an unchanged panel costs
///    zero USB traffic regardless of tick rate.
/// </summary>
public sealed class SceneRunner : IDisposable
{
    private readonly Compositor _compositor = new();
    private readonly DeviceWorker _worker;
    private readonly ISystemMetricsProvider _metrics;
    private readonly Timer _timer;
    private readonly Stopwatch _animationClock = Stopwatch.StartNew();
    private readonly object _lock = new();        // guards _profile
    private readonly object _renderLock = new();  // serializes rendering + submit

    private ProfileConfigV2? _profile;
    private bool _disposed;
    private bool _paused;
    private int _intervalMs = 1000;

    /// <summary>Frames per second for animated content (kept modest for device headroom and low footprint).</summary>
    public int AnimationFps { get; set; } = 8;

    public SceneRunner(DeviceWorker worker, ISystemMetricsProvider? metrics = null)
    {
        _worker = worker;
        _metrics = metrics ?? NullSystemMetricsProvider.Instance;
        _timer = new Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Raised (off the UI thread) with a copy of the composed device frame, for preview.</summary>
    public event Action<byte[]>? FrameRendered;

    /// <summary>Raised when composition fails (e.g. unsupported glyph / content too wide); null clears.</summary>
    public event Action<string?>? RenderError;

    public ProfileConfigV2? Profile { get { lock (_lock) return _profile; } }

    public void SetProfile(ProfileConfigV2 profile)
    {
        profile.Validate();
        int interval;
        lock (_lock)
        {
            _profile = profile;
            interval = ComputeIntervalMs(profile);
            _intervalMs = interval;
        }
        // Pause any running animation timer so an in-flight tick cannot race the
        // switch, render the new profile immediately (never skipped), then resume.
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        RenderCurrent(force: true);
        bool paused;
        lock (_lock) paused = _paused;
        if (interval != Timeout.Infinite && !paused)
            _timer.Change(interval, interval);
    }

    /// <summary>
    /// Stop the scene render loop so another source (e.g. an animation player)
    /// can own the device without the scene re-pushing its frame over the top.
    /// </summary>
    public void Pause()
    {
        lock (_lock) _paused = true;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        // Wait out a tick that was already rendering, so no stale scene frame can
        // reach the device (or the preview) after this returns.
        lock (_renderLock) { }
    }

    /// <summary>Resume the scene render loop and immediately restore the current scene.</summary>
    public void Resume()
    {
        int interval;
        lock (_lock)
        {
            _paused = false;
            interval = _intervalMs;
        }
        RenderCurrent(force: true);
        if (interval != Timeout.Infinite)
            _timer.Change(interval, interval);
    }

    private void Tick()
    {
        if (_disposed) return;
        RenderCurrent(force: false);
    }

    /// <summary>
    /// Compose the current profile and submit/preview it. All rendering is
    /// serialized by <see cref="_renderLock"/> so a timer tick and a SetProfile
    /// call never overlap (the source of the earlier random misbehaviour).
    /// Timer ticks skip if a render is already running; a forced render waits.
    /// </summary>
    private void RenderCurrent(bool force)
    {
        if (_disposed) return;
        bool taken = false;
        if (force) Monitor.Enter(_renderLock, ref taken);
        else Monitor.TryEnter(_renderLock, ref taken);
        if (!taken) return;
        try
        {
            ProfileConfigV2? profile;
            bool paused;
            lock (_lock) { profile = _profile; paused = _paused; }
            if (profile is null) return;
            if (paused && !force) return;      // a timer tick that raced Pause()

            double animationTime = _animationClock.Elapsed.TotalSeconds;
            var metrics = _metrics.Sample();
            RenderResult result;
            try
            {
                result = _compositor.Render(profile, DateTimeOffset.Now, animationTime, metrics);
                RenderError?.Invoke(null);
            }
            catch (Exception ex)
            {
                RenderError?.Invoke(ex.Message);
                return;
            }

            var device = result.DeviceFramebuffer;
            try { _worker.SubmitFrame(device); } catch { /* worker not accepting yet; preview still updates */ }
            FrameRendered?.Invoke(device);
        }
        finally
        {
            if (taken) Monitor.Exit(_renderLock);
        }
    }

    private int ComputeIntervalMs(ProfileConfigV2 profile)
    {
        // Every scene re-renders once per second. The DeviceWorker suppresses
        // duplicate frames, so a truly static scene uploads once and then costs
        // no USB traffic, while a clock advances each minute and a rainbow drifts
        // each second. Fast host-streamed animation is NOT used: each reliable
        // flow-controlled+committed upload takes ~150ms, and driving it faster
        // overwhelms the device so frames fail to commit. True smooth animation
        // needs a different device path (future work).
        return 1000;
    }

    private static bool HasTimeWidget(ProfileConfigV2 profile)
    {
        foreach (var r in profile.Regions)
            if (r.Enabled && r.Widget.Settings is ClockSettings or DateSettings)
                return true;
        return false;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
    }
}
