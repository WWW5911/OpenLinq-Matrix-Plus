using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly DeviceWorker _worker;
    private readonly SceneRunner _runner;
    private readonly AnimationPlayer _animPlayer;
    private Func<ProfileConfigV2> _sceneFactory;
    private bool _suppressReapply;
    private FrameAnimation? _animation;
    private bool _runnerPausedForAnimation;

    // What a background handoff needs to reproduce the panel exactly.
    private string? _animationPath;          // file the current animation came from
    private bool _animationMirrored;         // whether Mirror was applied to it
    private int? _lastAppliedBrightness;     // only re-sent if the user actually set one
    private string _sceneLabel = "Clock";    // the scene underneath any animation

    /// <summary>Set by the View: prompt for a file to open, returning its path or null if cancelled.</summary>
    public Func<Task<string?>>? RequestOpenPath { get; set; }

    /// <summary>Set by the View: prompt for a save location (suggested name), returning its path or null.</summary>
    public Func<string, Task<string?>>? RequestSavePath { get; set; }

    public MainViewModel(ISystemMetricsProvider? metrics = null)
    {
        UpdatePreview(new byte[Matrix900.FrameSize]);

        _worker = new DeviceWorker();
        _worker.StatusChanged += OnStatusChanged;
        _worker.Start();

        _runner = new SceneRunner(_worker, metrics);
        _runner.FrameRendered += OnFrameRendered;
        _runner.RenderError += msg => Dispatcher.UIThread.Post(() => ErrorText = msg);

        _animPlayer = new AnimationPlayer(_worker);
        _animPlayer.FrameReady += OnAnimationFrame;
        _animPlayer.DeviceIntervalMs = AnimationPlayer.IntervalForFps((double)AnimationFps);

        _sceneFactory = () => ScenePresets.Clock(color: FgColorHex);
        ReapplyScene();

        Editor = new EditorViewModel(ApplyEditorProfile, () => CurrentProfile());
    }

    /// <summary>The free-layout editor (second tab). Shares this VM's device + preview pipeline.</summary>
    public EditorViewModel Editor { get; }

    private void ApplyEditorProfile(ProfileConfigV2 profile)
    {
        EnsureAnimationStopped();
        _sceneFactory = () => profile;
        SceneName = _sceneLabel = "Editor";
        _suppressReapply = true;
        RainbowEnabled = profile.Effect is ForegroundRainbowEffect;
        _suppressReapply = false;
        _runner.SetProfile(profile);
    }

    // ---- bound state ------------------------------------------------------

    [ObservableProperty] private Bitmap? _previewBitmap;

    public IReadOnlyList<int> BrightnessOptions { get; } = new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };
    public IReadOnlyList<HorizontalAlignment> AlignOptions { get; } =
        new[] { HorizontalAlignment.Start, HorizontalAlignment.Center, HorizontalAlignment.End };

    [ObservableProperty] private bool _deviceAvailable;
    [ObservableProperty] private string _statusText = "Starting…";
    [ObservableProperty] private string? _devicePath;
    [ObservableProperty] private string? _errorText;
    [ObservableProperty] private string _detailStats = "";
    [ObservableProperty] private string _renderInfo = "";
    [ObservableProperty] private string _sceneName = "Clock";
    private long _renderCount;
    [ObservableProperty] private int _selectedBrightness = 50;
    [ObservableProperty] private string _colorHex = "#F2A3C3";
    [ObservableProperty] private string _fgColorHex = "#FFFFFF";
    [ObservableProperty] private string _textInput = "SAKURA";
    [ObservableProperty] private HorizontalAlignment _selectedAlign = HorizontalAlignment.Center;
    [ObservableProperty] private bool _rainbowEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPlayAnimation))]
    private bool _animationLoaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPlayAnimation))]
    private bool _animationPlaying;

    [ObservableProperty] private bool _animationPaused;
    [ObservableProperty] private bool _playAnimationOnDevice = true;

    /// <summary>Play is available once an animation is loaded and not already running.</summary>
    public bool CanPlayAnimation => AnimationLoaded && !AnimationPlaying;
    [ObservableProperty] private string _animationInfo = "No animation loaded.";

    /// <summary>Device render rate for animation playback (frames/second, 0.0–5.0, one
    /// decimal). The panel commits a full image with a settle gap, so only low rates
    /// are reliable (≈1–2 fps); higher rates can freeze the panel on one frame.</summary>
    [ObservableProperty] private decimal _animationFps = 1.0m;

    public const decimal MinAnimationFps = 0.0m;
    public const decimal MaxAnimationFps = 5.0m;

    partial void OnAnimationFpsChanged(decimal value)
    {
        double fps = (double)Math.Clamp(value, MinAnimationFps, MaxAnimationFps);
        _animPlayer.DeviceIntervalMs = AnimationPlayer.IntervalForFps(fps);   // 0 fps holds
        if (AnimationPlaying && _animation is not null)
            _animPlayer.Play(_animation, PlayAnimationOnDevice, _animPlayer.CurrentIndex);   // new rate, same frame
    }

    partial void OnRainbowEnabledChanged(bool value)
    {
        if (_suppressReapply) return;
        ReapplyScene();
    }

    // ---- commands ---------------------------------------------------------

    [RelayCommand]
    private void ApplyBrightness() => TryRun(() =>
    {
        _worker.SetBrightness(SelectedBrightness);
        _lastAppliedBrightness = SelectedBrightness;
    });

    [RelayCommand]
    private void ShowClock() => SetScene("Clock", () => ScenePresets.Clock(color: FgColorHex));

    [RelayCommand]
    private void ShowDate() => SetScene("Date", () => ScenePresets.Date(color: FgColorHex));

    [RelayCommand]
    private void ShowText() => SetScene("Text", () => ScenePresets.Text(TextInput, FgColorHex, SelectedAlign));

    [RelayCommand]
    private void ShowColor() => SetScene("Solid color", () => ScenePresets.SolidColor(ColorHex));

    [RelayCommand]
    private void ShowBlank() => SetScene("Blank", ScenePresets.Blank);

    [RelayCommand]
    private async Task ExportProfile()
    {
        if (RequestSavePath is null) return;
        try
        {
            ErrorText = null;
            var profile = CurrentProfile();
            string json = ProfileSerializer.Serialize(profile);
            string? path = await RequestSavePath($"{Sanitize(SceneName)}.nexprofile.json");
            if (path is null) return;
            await File.WriteAllTextAsync(path, json);
            StatusText = $"Exported profile to {Path.GetFileName(path)}";
        }
        catch (Exception ex) { ErrorText = $"Export failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task ImportProfile()
    {
        if (RequestOpenPath is null) return;
        try
        {
            ErrorText = null;
            string? path = await RequestOpenPath();
            if (path is null) return;
            string json = await File.ReadAllTextAsync(path);
            var profile = ProfileSerializer.Deserialize(json);
            ApplyImportedProfile(profile, Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception ex) { ErrorText = $"Import failed: {ex.Message}"; }
    }

    // ---- animation --------------------------------------------------------

    [RelayCommand]
    private async Task ImportAnimation()
    {
        if (RequestOpenPath is null) return;
        try
        {
            ErrorText = null;
            string? path = await RequestOpenPath();
            if (path is null) return;
            string json = await File.ReadAllTextAsync(path);
            var animation = FrameAnimationLoader.Load(json);
            _animPlayer.Stop();
            AnimationPlaying = false;
            AnimationPaused = false;
            _animation = animation;
            _animationPath = path;
            _animationMirrored = false;
            AnimationLoaded = true;
            AnimationInfo = $"{Path.GetFileName(path)} — {animation.Count} frames @ {animation.Fps:0.#} fps";
            // Hold the scene loop and show the first frame; nothing is pushed to
            // the device until Play (and only then if "play on panel" is on).
            PauseRunnerForAnimation();
            UpdatePreview(animation.DeviceFrames[0]);
            SceneName = "Animation (ready)";
        }
        catch (Exception ex) { ErrorText = $"Animation import failed: {ex.Message}"; }
    }

    [RelayCommand]
    private void PlayAnimation()
    {
        if (_animation is null) return;
        TryRun(() =>
        {
            PauseRunnerForAnimation();
            if (_animPlayer.IsPaused) _animPlayer.Resume();      // continue from the held frame
            else _animPlayer.Play(_animation, PlayAnimationOnDevice);
            AnimationPlaying = true;
            AnimationPaused = false;
            SceneName = "Animation (playing)";
        });
    }

    [RelayCommand]
    private void PauseAnimation()
    {
        // Freeze on the current frame: stop advancing but DON'T hand the panel
        // back to the scene loop, so the last frame stays on the display.
        _animPlayer.Pause();
        AnimationPlaying = false;
        AnimationPaused = true;
        SceneName = "Animation (paused)";
    }

    [RelayCommand]
    private void StopAnimation()
    {
        _animPlayer.Stop();
        AnimationPlaying = false;
        AnimationPaused = false;
        ResumeRunnerIfPaused();              // restore the previous scene on the panel
        SceneName = "Animation (ready)";
    }

    [RelayCommand]
    private void MirrorAnimation()
    {
        if (_animation is null) return;
        bool wasPlaying = AnimationPlaying;
        _animPlayer.Stop();
        AnimationPlaying = false;
        AnimationPaused = false;
        _animation = _animation.MirroredHorizontally();
        _animationMirrored = !_animationMirrored;
        UpdatePreview(_animation.DeviceFrames[0]);
        if (wasPlaying) PlayAnimation();
    }

    partial void OnPlayAnimationOnDeviceChanged(bool value)
    {
        if (AnimationPlaying && _animation is not null)
            _animPlayer.Play(_animation, value, _animPlayer.CurrentIndex);   // new target, same frame
    }

    /// <summary>Stop any animation and hand the panel back to the scene loop. Called by every scene change.</summary>
    private void EnsureAnimationStopped()
    {
        if (_animPlayer.IsPlaying || _animPlayer.IsPaused)
        {
            _animPlayer.Stop();
            AnimationPlaying = false;
            AnimationPaused = false;
        }
        ResumeRunnerIfPaused();
    }

    private void PauseRunnerForAnimation()
    {
        if (_runnerPausedForAnimation) return;
        _runner.Pause();
        _runnerPausedForAnimation = true;
    }

    private void ResumeRunnerIfPaused()
    {
        if (!_runnerPausedForAnimation) return;
        _runnerPausedForAnimation = false;
        _runner.Resume();
    }

    private void OnAnimationFrame(byte[] deviceFrame)
        => Dispatcher.UIThread.Post(() =>
        {
            UpdatePreview(deviceFrame);
            RenderInfo = $"animation  playing={AnimationPlaying}  onDevice={PlayAnimationOnDevice}";
        });

    private void ApplyImportedProfile(ProfileConfigV2 profile, string label)
    {
        EnsureAnimationStopped();
        _sceneFactory = () => profile;
        SceneName = _sceneLabel = label.Length == 0 ? "Imported" : label;
        _suppressReapply = true;
        RainbowEnabled = profile.Effect is ForegroundRainbowEffect;
        _suppressReapply = false;
        if (profile.Brightness is int pct) ApplyBrightnessValue(pct);
        // Apply the imported profile verbatim (not via ReapplyScene) so its effect
        // and per-widget settings survive exactly as authored.
        _runner.SetProfile(profile);
    }

    private ProfileConfigV2 CurrentProfile()
    {
        var profile = _runner.Profile ?? _sceneFactory();
        if (profile.Brightness is null) profile = profile with { Brightness = SelectedBrightness };
        return profile;
    }

    // ---- background handoff ----------------------------------------------

    /// <summary>Capture what the panel is showing so the background runner can carry on from it.</summary>
    public SessionState CaptureSession()
    {
        var scene = _runner.Profile ?? _sceneFactory();
        bool animating = _animation is not null && _animationPath is not null
            && (AnimationPlaying || AnimationPaused) && PlayAnimationOnDevice;
        return new SessionState
        {
            Mode = animating ? SessionMode.Animation : SessionMode.Profile,
            Label = _sceneLabel,
            Brightness = _lastAppliedBrightness,
            Profile = scene,
            Animation = animating
                ? new AnimationSession
                {
                    Path = _animationPath!,
                    Fps = (double)AnimationFps,
                    Mirror = _animationMirrored,
                    Paused = AnimationPaused,
                    FrameIndex = _animPlayer.CurrentIndex,
                }
                : null,
        };
    }

    /// <summary>Continue from a session saved by the background runner (same scene, same frame).</summary>
    public void RestoreSession(SessionState session)
    {
        if (session.Brightness is int b) ApplyBrightnessValue(b);
        if (session.Profile is not null)
        {
            try { ApplyImportedProfile(session.Profile, session.Label ?? "Restored"); }
            catch (Exception ex) { ErrorText = $"Could not restore the scene: {ex.Message}"; }
        }

        if (session.Mode != SessionMode.Animation || session.Animation is not { } a) return;
        try
        {
            var animation = FrameAnimationLoader.Load(File.ReadAllText(a.Path));
            if (a.Mirror) animation = animation.MirroredHorizontally();
            _animation = animation;
            _animationPath = a.Path;
            _animationMirrored = a.Mirror;
            AnimationLoaded = true;
            AnimationInfo = $"{Path.GetFileName(a.Path)} — {animation.Count} frames @ {animation.Fps:0.#} fps";
            AnimationFps = Math.Clamp((decimal)a.Fps, MinAnimationFps, MaxAnimationFps);
            PlayAnimationOnDevice = true;

            PauseRunnerForAnimation();
            _animPlayer.Play(animation, toDevice: true, startIndex: a.FrameIndex);
            AnimationPlaying = true;
            SceneName = "Animation (playing)";
            if (a.Paused) PauseAnimation();
        }
        catch (Exception ex) { ErrorText = $"Could not restore the animation: {ex.Message}"; }
    }

    private void ApplyBrightnessValue(int pct)
    {
        try { _worker.SetBrightness(pct); _lastAppliedBrightness = pct; }
        catch { /* invalid value or device absent */ }
        SelectedBrightness = NearestBrightnessOption(pct);
    }

    private int NearestBrightnessOption(int pct)
    {
        int best = BrightnessOptions[0];
        foreach (int o in BrightnessOptions)
            if (Math.Abs(o - pct) < Math.Abs(best - pct)) best = o;
        return best;
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "profile" : name;
    }

    // ---- helpers ----------------------------------------------------------

    private void SetScene(string name, Func<ProfileConfigV2> factory)
    {
        EnsureAnimationStopped();
        SceneName = _sceneLabel = name;
        _sceneFactory = factory;
        ReapplyScene();
    }

    private void ReapplyScene()
    {
        TryRun(() =>
        {
            var profile = _sceneFactory();
            if (RainbowEnabled && profile.Regions.Count > 0)
                profile = profile with { Effect = new ForegroundRainbowEffect { Speed = 0.3 } };
            _runner.SetProfile(profile);
        });
    }

    private void TryRun(Action action)
    {
        try { ErrorText = null; action(); }
        catch (Exception ex) { ErrorText = ex.Message; }
    }

    private void OnFrameRendered(byte[] deviceFrame)
        => Dispatcher.UIThread.Post(() =>
        {
            _renderCount++;
            int lit = 0;
            for (int i = 0; i < deviceFrame.Length; i += 3)
                if (deviceFrame[i] != 0 || deviceFrame[i + 1] != 0 || deviceFrame[i + 2] != 0) lit++;
            RenderInfo = $"scene={SceneName}  rainbow={RainbowEnabled}  frames={_renderCount}  lit={lit}";
            UpdatePreview(deviceFrame);
        });

    private void OnStatusChanged(DeviceWorkerSnapshot s)
    {
        Dispatcher.UIThread.Post(() =>
        {
            DeviceAvailable = s.DeviceAvailable;
            DevicePath = s.DevicePath;
            StatusText = s.DeviceAvailable ? "Matrix900 connected"
                : (s.Running ? "Searching for Matrix900…" : "Stopped");
            if (!string.IsNullOrEmpty(s.LastDisplayError)) ErrorText = s.LastDisplayError;
            DetailStats =
                $"Uploads {s.SuccessfulUploads}   Dupes skipped {s.DuplicateFramesSkipped}   " +
                $"Failed {s.FrameTransactionsFailed}   Pending {s.PendingCommands}" +
                (s.MultipleDeviceWarning is { } w ? $"\n{w}" : "");
        });
    }

    private unsafe void UpdatePreview(byte[] deviceFrame)
    {
        int w = Matrix900.MatrixWidth, h = Matrix900.MatrixHeight;
        // A fresh bitmap each frame guarantees the Image re-uploads its texture
        // (mutating one WriteableBitmap in place is cached and never repaints).
        var wb = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = wb.Lock())
        {
            byte* basePtr = (byte*)fb.Address;
            int stride = fb.RowBytes;
            for (int y = 0; y < h; y++)
            {
                byte* rowPtr = basePtr + y * stride;
                for (int x = 0; x < w; x++)
                {
                    int src = (y * w + x) * 3;
                    byte* px = rowPtr + x * 4;
                    px[0] = deviceFrame[src + 2]; // B
                    px[1] = deviceFrame[src + 1]; // G
                    px[2] = deviceFrame[src];     // R
                    px[3] = 255;
                }
            }
        }
        // Do not Dispose the previous bitmap here: Avalonia's render thread may
        // still be drawing it, and disposing in-use bitmaps caused random blank/
        // flicker frames. Let the GC reclaim the small (90x10) bitmaps.
        PreviewBitmap = wb;
    }

    public void Shutdown()
    {
        try { _animPlayer.Dispose(); } catch { }
        try { _runner.Dispose(); } catch { }
        try { _worker.StatusChanged -= OnStatusChanged; _worker.Stop(); } catch { }
    }
}
