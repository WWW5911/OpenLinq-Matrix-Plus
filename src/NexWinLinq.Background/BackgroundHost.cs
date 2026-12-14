using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;
using NexWinLinq.Platform.Windows;

namespace NexWinLinq.Background;

/// <summary>
/// Entry point of the lightweight background mode (<c>NexWinLinq.exe --background</c>).
/// It keeps the panel showing the saved session — a scene or an animation — with
/// only the Core engine and a Win32 tray icon loaded, so it runs at a fraction of
/// the GUI's memory. Clicking the tray icon hands the panel back to the GUI.
/// </summary>
public static class BackgroundHost
{
    public const string Argument = "--background";
    public const string RestoreArgument = "--restore-session";

    public static int Run()
    {
        using var mutex = new Mutex(initiallyOwned: true, InstanceCoordinator.RunnerMutexName, out bool createdNew);
        if (!createdNew) return 0;                      // a runner is already in the tray
        try { return new Runner(mutex).Run(); }
        finally { try { mutex.ReleaseMutex(); } catch { /* released earlier for a GUI handoff */ } }
    }

    private sealed class Runner
    {
        private enum ExitReason { None, OpenGui, Handoff, Exit }

        private const int CmdStatus = 100, CmdOpen = 1, CmdTogglePause = 2, CmdExit = 3;
        private const int ExternalHandoff = 1;

        private readonly Mutex _mutex;
        private readonly SessionState _session;
        private DeviceWorker? _worker;
        private SceneRunner? _scene;
        private AnimationPlayer? _player;
        private ISystemMetricsProvider _metrics = NullSystemMetricsProvider.Instance;
        private TrayWindow? _tray;
        private Timer? _trimTimer;
        private ExitReason _exit;
        private bool _stopped;

        public Runner(Mutex mutex)
        {
            _mutex = mutex;
            _session = SessionStore.TryLoad() ?? new SessionState
            {
                Mode = SessionMode.Profile, Label = "Clock", Profile = ScenePresets.Clock(),
            };
        }

        public int Run()
        {
            using var handoff = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceCoordinator.HandoffEventName);
            RegisteredWaitHandle? wait = null;
            try
            {
                StartPanel();
                _tray = new TrayWindow(Tooltip(), MenuItems, OnCommand,
                    onLeftClick: () => Finish(ExitReason.OpenGui),
                    onExternal: code => { if (code == ExternalHandoff) Finish(ExitReason.Handoff); },
                    onSessionEnding: () => StopPanel());
                _tray.ShowBalloon("NexWinLinq 已在背景運行",
                    "面板持續播放中。點擊右下角的櫻花圖示可重新開啟視窗。");

                // A GUI started elsewhere sets this event to ask for the panel back.
                wait = ThreadPool.RegisterWaitForSingleObject(handoff,
                    (_, _) => _tray?.PostExternal(ExternalHandoff), null, Timeout.Infinite, executeOnlyOnce: false);

                // Start-up touches many pages the steady loop never uses again — give them back.
                _trimTimer = new Timer(_ => WorkingSetTrimmer.Trim(), null,
                    TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(30));

                _tray.Run();
            }
            finally
            {
                wait?.Unregister(null);
                _trimTimer?.Dispose();
                StopPanel();                            // saves the session and releases the device
                _tray?.Dispose();
            }

            if (_exit == ExitReason.OpenGui)
            {
                // Let go of the mutex before the GUI starts so it never waits on us.
                try { _mutex.ReleaseMutex(); } catch { }
                SelfLauncher.TryStart(RestoreArgument);
            }
            return 0;
        }

        // ---- panel ------------------------------------------------------------

        private void StartPanel()
        {
            _worker = new DeviceWorker();
            _worker.Start();
            if (_session.Brightness is int b)
            {
                try { _worker.SetBrightness(b); } catch { /* invalid value: leave the panel as is */ }
            }

            if (_session.Mode == SessionMode.Animation && _session.Animation is { } a && TryLoad(a) is { } animation)
            {
                _player = new AnimationPlayer(_worker)
                {
                    DeviceIntervalMs = AnimationPlayer.IntervalForFps(Math.Clamp(a.Fps, 0, 5)),
                };
                _player.Play(animation, toDevice: true, startIndex: a.FrameIndex);
                if (a.Paused) _player.Pause();
                return;
            }

            var profile = _session.Profile ?? ScenePresets.Clock();
            if (UsesMetrics(profile))
            {
                // Sensor library is only loaded when a widget actually needs it.
                try { _metrics = new WindowsSystemMetricsProvider(); } catch { }
            }
            _scene = new SceneRunner(_worker, _metrics);
            try { _scene.SetProfile(profile); }
            catch { _scene.SetProfile(ScenePresets.Clock()); }
        }

        private void StopPanel()
        {
            if (_stopped) return;
            _stopped = true;
            try { SessionStore.Save(CaptureSession()); } catch { }
            try { _player?.Dispose(); } catch { }
            try { _scene?.Dispose(); } catch { }
            try { _worker?.Dispose(); } catch { }       // stops the worker thread and closes the HID handle
            try { _metrics.Dispose(); } catch { }
        }

        private SessionState CaptureSession()
        {
            if (_player is not null && _session.Animation is { } a)
                return _session with
                {
                    Animation = a with { FrameIndex = _player.CurrentIndex, Paused = _player.IsPaused },
                };
            return _session;
        }

        private static FrameAnimation? TryLoad(AnimationSession a)
        {
            try
            {
                if (!File.Exists(a.Path)) return null;
                var animation = FrameAnimationLoader.Load(File.ReadAllText(a.Path));
                return a.Mirror ? animation.MirroredHorizontally() : animation;
            }
            catch { return null; }
        }

        private static bool UsesMetrics(ProfileConfigV2 profile)
            => profile.Regions.Any(r => r.Enabled && r.Widget.Settings is SystemMetricSettings or MetricBarSettings);

        // ---- tray -------------------------------------------------------------

        private void Finish(ExitReason reason)
        {
            if (_exit != ExitReason.None) return;
            _exit = reason;
            _tray?.Close();
        }

        private void OnCommand(int id)
        {
            switch (id)
            {
                case CmdOpen: Finish(ExitReason.OpenGui); break;
                case CmdExit: Finish(ExitReason.Exit); break;
                case CmdTogglePause when _player is not null:
                    if (_player.IsPaused) _player.Resume(); else _player.Pause();
                    _tray?.SetTooltip(Tooltip());
                    break;
            }
        }

        private IReadOnlyList<TrayMenuItem> MenuItems()
        {
            var items = new List<TrayMenuItem>
            {
                new(CmdStatus, StatusLine(), Enabled: false),
                TrayMenuItem.Separator,
                new(CmdOpen, "開啟 NexWinLinq"),
            };
            if (_player is not null)
                items.Add(new(CmdTogglePause, _player.IsPaused ? "繼續播放動畫" : "暫停動畫"));
            items.Add(TrayMenuItem.Separator);
            items.Add(new(CmdExit, "完全退出"));
            return items;
        }

        private string StatusLine()
        {
            if (_player is not null && _session.Animation is { } a)
                return $"動畫：{Label()} · {a.Fps:0.0} fps{(_player.IsPaused ? "（暫停）" : "")}";
            return $"場景：{Label()}";
        }

        private string Tooltip() => $"NexWinLinq · 背景運行\n{StatusLine()}";

        private string Label()
        {
            if (_player is not null && _session.Animation is { } a)
                return Path.GetFileNameWithoutExtension(a.Path);
            return string.IsNullOrWhiteSpace(_session.Label) ? "場景" : _session.Label!;
        }
    }
}

/// <summary>Collects garbage and returns unused pages to the OS.</summary>
public static class WorkingSetTrimmer
{
    public static void Trim()
    {
        try
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            NativeMethods.EmptyWorkingSet(NativeMethods.GetCurrentProcess());
        }
        catch { /* best effort */ }
    }
}
