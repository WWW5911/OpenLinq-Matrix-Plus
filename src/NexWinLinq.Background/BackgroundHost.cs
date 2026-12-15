using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using NexWinLinq.Core;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Runtime;
using NexWinLinq.Platform.Windows;

namespace NexWinLinq.Background;

/// <summary>
/// Entry point of the lightweight background mode (<c>OpenLinqMatrixPlus.exe --background</c>).
/// It keeps the strip showing what the person chose — read from the same
/// settings the GUI writes — with only the Core engine and a Win32 tray icon
/// loaded, so it runs at a fraction of the GUI's memory. The tray menu can switch
/// scenes without opening the window; clicking the icon hands back to the GUI.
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

        private const int CmdStatus = 100, CmdOpen = 1, CmdTogglePause = 2, CmdExit = 3, CmdStartup = 4, CmdSwitchBase = 200;
        private const int ExternalHandoff = 1, ExternalControl = 2;

        private readonly Mutex _mutex;
        private readonly SessionState? _session;          // read once: where the GUI left off
        private IReadOnlyList<SceneEntry> _entries;
        private readonly ConcurrentQueue<(JsonObject Request, TaskCompletionSource<JsonObject> Answer)> _requests = new();
        private ControlServer? _control;
        private AppSettings _settings;
        private ProfileConfigV2? _customProfile;          // a designer layout carried over from the GUI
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
            _settings = AppSettingsStore.Load();
            L.Use(_settings.Language);                                 // tray menu in the chosen language
            _session = SessionStore.TryLoad();
            _entries = SceneCatalog.AllEntries(new SceneLibrary());   // built-ins + 我的畫面
            if (_session is { Mode: SessionMode.Profile, Label: SessionState.CustomDesignLabel, Profile: { } custom })
                _customProfile = custom;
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
                    onExternal: code =>
                    {
                        if (code == ExternalHandoff) Finish(ExitReason.Handoff);
                        else if (code == ExternalControl) DrainRequests();
                    },
                    onSessionEnding: () => StopPanel());
                _tray.ShowBalloon(L.F("Tray.BalloonTitle", AppInfo.Name), L.T("Tray.BalloonText"));

                // A GUI started elsewhere sets this event to ask for the panel back.
                wait = ThreadPool.RegisterWaitForSingleObject(handoff,
                    (_, _) => _tray?.PostExternal(ExternalHandoff), null, Timeout.Infinite, executeOnlyOnce: false);

                // An AI assistant (MCP) sends designs here; they are handled on this (the tray) thread.
                _control = new ControlServer(QueueRequest);
                _control.Start();

                // Start-up touches many pages the steady loop never uses again — give them back.
                _trimTimer = new Timer(_ => WorkingSetTrimmer.Trim(), null,
                    TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(30));

                _tray.Run();
            }
            finally
            {
                wait?.Unregister(null);
                try { _control?.Dispose(); } catch { }
                while (_requests.TryDequeue(out var r)) r.Answer.TrySetResult(ControlChannel.Fail("the app is closing."));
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
            if ((_settings.Brightness ?? _session?.Brightness) is int b)
            {
                try { _worker.SetBrightness(b); } catch { /* invalid value: leave the panel as is */ }
            }
            ShowCurrent(continueFromSession: true);
        }

        /// <summary>Put the current selection (or a carried-over design) on the strip.</summary>
        private void ShowCurrent(bool continueFromSession)
        {
            StopPlayback();
            var sel = _settings.Scene;

            if (_customProfile is null && sel.Kind == SceneKind.Animation && TryLoad(sel) is { } animation)
            {
                int frame = 0;
                bool paused = false;
                if (continueFromSession && _session?.Animation is { } a && SameFile(a.Path, sel.Path))
                {
                    frame = a.FrameIndex;
                    paused = a.Paused;
                }
                double fps = SceneCatalog.ClampAnimationFps(sel.AnimationFps);
                _player = new AnimationPlayer(_worker!) { DeviceIntervalMs = AnimationPlayer.IntervalForFps(fps) };
                _player.Play(animation, toDevice: true, startIndex: frame);
                if (paused) _player.Pause();
                return;
            }

            var profile = _customProfile ?? SceneCatalog.Build(sel, _settings.WeekdayLanguage) ?? ScenePresets.Clock();
            if (SceneCatalog.UsesMetrics(profile) && _metrics is NullSystemMetricsProvider)
            {
                // The sensor library is only loaded once a widget actually needs it.
                try { _metrics = new WindowsSystemMetricsProvider(); } catch { }
            }
            _scene = new SceneRunner(_worker!, _metrics);
            try { _scene.SetProfile(profile); }
            catch { _scene.SetProfile(ScenePresets.Clock()); }
        }

        private void StopPlayback()
        {
            try { _player?.Dispose(); } catch { }
            try { _scene?.Dispose(); } catch { }
            _player = null;
            _scene = null;
        }

        private void SwitchTo(SceneEntry entry)
        {
            _customProfile = null;
            _settings = _settings with { Scene = _settings.Scene with { Kind = entry.Kind, Path = entry.Path } };
            try { AppSettingsStore.Save(_settings); } catch { }   // the GUI opens on the same choice
            ShowCurrent(continueFromSession: false);
            _tray?.SetTooltip(Tooltip());
        }

        private void StopPanel()
        {
            if (_stopped) return;
            _stopped = true;
            try { SessionStore.Save(CaptureSession()); } catch { }
            StopPlayback();
            try { _worker?.Dispose(); } catch { }       // stops the worker thread and closes the HID handle
            try { _metrics.Dispose(); } catch { }
        }

        private SessionState CaptureSession()
        {
            var sel = _settings.Scene;
            int? brightness = _settings.Brightness ?? _session?.Brightness;
            if (_player is not null && sel.Path is not null)
            {
                return new SessionState
                {
                    Mode = SessionMode.Animation,
                    Label = CurrentTitle(),
                    Brightness = brightness,
                    Profile = SceneCatalog.Clock(sel.Clock),
                    Animation = new AnimationSession
                    {
                        Path = sel.Path,
                        Fps = sel.AnimationFps,
                        Mirror = sel.AnimationMirror,
                        Paused = _player.IsPaused,
                        FrameIndex = _player.CurrentIndex,
                    },
                };
            }
            return new SessionState
            {
                Mode = SessionMode.Profile,
                Label = _customProfile is not null ? SessionState.CustomDesignLabel : CurrentTitle(),
                Brightness = brightness,
                Profile = _customProfile ?? SceneCatalog.Build(sel, _settings.WeekdayLanguage) ?? ScenePresets.Clock(),
            };
        }

        private static FrameAnimation? TryLoad(SceneSelection sel)
        {
            try
            {
                if (sel.Path is null || !File.Exists(sel.Path)) return null;
                var animation = FrameAnimationLoader.Load(File.ReadAllText(sel.Path));
                return sel.AnimationMirror ? animation.MirroredHorizontally() : animation;
            }
            catch { return null; }
        }

        private static bool SameFile(string? a, string? b)
            => string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);

        // ---- AI control (MCP) ---------------------------------------------------

        private Task<JsonObject> QueueRequest(JsonObject request)
        {
            var answer = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            _requests.Enqueue((request, answer));
            _tray?.PostExternal(ExternalControl);
            return answer.Task;
        }

        private void DrainRequests()
        {
            while (_requests.TryDequeue(out var r))
            {
                try { r.Answer.TrySetResult(HandleRequest(r.Request)); }
                catch (Exception ex) { r.Answer.TrySetResult(ControlChannel.Fail(ex.Message)); }
            }
        }

        private JsonObject HandleRequest(JsonObject request)
        {
            string op = request["op"]?.GetValue<string>() ?? "";
            if (op == "status") return Status();
            if (!_settings.AllowAiControl) return ControlChannel.Fail(ControlChannel.NotAllowed);
            switch (op)
            {
                case "list":
                    return ControlChannel.Ok(new JsonObject
                    {
                        ["scenes"] = new JsonArray(_entries.Select(e => (JsonNode)new JsonObject
                        {
                            ["title"] = e.Title, ["kind"] = e.Kind.ToString().ToLowerInvariant(), ["path"] = e.Path,
                        }).ToArray()),
                    });
                case "show":
                {
                    if (!Enum.TryParse<SceneKind>(request["kind"]?.GetValue<string>(), ignoreCase: true, out var kind))
                        return ControlChannel.Fail("unknown scene kind.");
                    string? path = request["path"]?.GetValue<string>();
                    _entries = SceneCatalog.AllEntries(new SceneLibrary());      // the AI may have just added it
                    var entry = _entries.FirstOrDefault(e => e.Kind == kind
                        && string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase));
                    if (entry is null) return ControlChannel.Fail("that scene is not in the app.");
                    if (request["fps"] is JsonValue fv && fv.TryGetValue<double>(out var fps))
                        _settings = _settings with { Scene = _settings.Scene with { AnimationFps = Math.Round(SceneCatalog.ClampAnimationFps(fps), 1) } };
                    SwitchTo(entry);
                    return ControlChannel.Ok();
                }
                case "showProfile":
                {
                    if (request["profile"] is not JsonObject p) return ControlChannel.Fail("'profile' is required.");
                    var profile = ProfileSerializer.Deserialize(p.ToJsonString());
                    profile.Validate();
                    _customProfile = profile;
                    ShowCurrent(continueFromSession: false);
                    _tray?.SetTooltip(Tooltip());
                    return ControlChannel.Ok();
                }
                case "brightness":
                {
                    int pct = request["percent"]?.GetValue<int>() ?? 0;
                    if (pct is < 1 or > 100) return ControlChannel.Fail("'percent' must be 1–100.");
                    _worker?.SetBrightness(pct);
                    _settings = _settings with { Brightness = pct };
                    try { AppSettingsStore.Save(_settings); } catch { }
                    return ControlChannel.Ok();
                }
                default:
                    return ControlChannel.Fail($"unknown request '{op}'.");
            }
        }

        private JsonObject Status()
        {
            var o = new JsonObject
            {
                ["app"] = "tray",
                ["aiControlAllowed"] = _settings.AllowAiControl,
                ["stripConnected"] = _worker?.Snapshot.DeviceAvailable ?? false,
                ["showing"] = CurrentTitle(),
                ["kind"] = _customProfile is not null ? "aiOrStudioDesign" : _settings.Scene.Kind.ToString().ToLowerInvariant(),
                ["brightness"] = _settings.Brightness ?? _session?.Brightness,
            };
            if (_player is not null) { o["animationFps"] = _settings.Scene.AnimationFps; o["paused"] = _player.IsPaused; }
            var profile = _customProfile ?? (_player is null ? SceneCatalog.Build(_settings.Scene, _settings.WeekdayLanguage) : null);
            if (profile is not null) o["profile"] = JsonNode.Parse(ProfileSerializer.Serialize(profile));
            return ControlChannel.Ok(o);
        }

        // ---- tray -------------------------------------------------------------

        private void Finish(ExitReason reason)
        {
            if (_exit != ExitReason.None) return;
            _exit = reason;
            _tray?.Close();
        }

        private void OnCommand(int id)
        {
            if (id >= CmdSwitchBase && id < CmdSwitchBase + _entries.Count)
            {
                SwitchTo(_entries[id - CmdSwitchBase]);
                return;
            }
            switch (id)
            {
                case CmdOpen: Finish(ExitReason.OpenGui); break;
                case CmdExit: Finish(ExitReason.Exit); break;
                case CmdTogglePause when _player is not null:
                    if (_player.IsPaused) _player.Resume(); else _player.Pause();
                    _tray?.SetTooltip(Tooltip());
                    break;
                case CmdStartup: ToggleStartup(); break;
            }
        }

        /// <summary>開機時自動在背景執行, flipped from the tray: same effect as the switch in 設定.</summary>
        private void ToggleStartup()
        {
            bool on = !StartupRegistration.IsActive();
            if (!StartupRegistration.SetByUser(on)) return;
            _settings = _settings with { StartWithWindows = on };
            try { AppSettingsStore.Save(_settings); } catch { }   // the GUI shows the same choice
        }

        private IReadOnlyList<TrayMenuItem> MenuItems()
        {
            var items = new List<TrayMenuItem>
            {
                new(CmdStatus, StatusLine(), Enabled: false),
                TrayMenuItem.Separator,
                new(CmdOpen, L.F("Tray.Open", AppInfo.Name)),
            };
            if (_player is not null)
                items.Add(new(CmdTogglePause, _player.IsPaused ? L.T("Tray.Resume") : L.T("Tray.Pause")));

            var current = _customProfile is null ? SceneCatalog.Find(_entries, _settings.Scene) : null;
            var choices = _entries.Select((e, i) => new TrayMenuItem(CmdSwitchBase + i, e.Title,
                Checked: ReferenceEquals(e, current))).ToList();
            items.Add(new TrayMenuItem(0, L.T("Tray.SwitchTo"), Children: choices));

            items.Add(TrayMenuItem.Separator);
            items.Add(new(CmdStartup, L.T("Settings.StartWithWindows"), Checked: StartupRegistration.IsActive()));
            items.Add(new(CmdExit, L.T("Tray.Exit")));
            return items;
        }

        private string CurrentTitle()
        {
            if (_customProfile is not null) return L.T("Scene.CustomDesign");
            return SceneCatalog.Find(_entries, _settings.Scene)?.Title ?? L.T("Scene.Generic");
        }

        private string StatusLine()
        {
            if (_player is not null)
                return L.F("Tray.ShowingAnimation", CurrentTitle(), _settings.Scene.AnimationFps) + (_player.IsPaused ? L.T("Tray.Paused") : "");
            return L.F("Tray.Showing", CurrentTitle());
        }

        private string Tooltip() => L.F("Tray.Tooltip", AppInfo.Name) + "\n" + StatusLine();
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
