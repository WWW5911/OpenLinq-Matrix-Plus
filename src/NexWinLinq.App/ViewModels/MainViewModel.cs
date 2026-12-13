using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly DeviceWorker _worker;
    private readonly SceneRunner _runner;
    private Func<ProfileConfigV2> _sceneFactory;

    public MainViewModel()
    {
        UpdatePreview(new byte[Matrix900.FrameSize]);

        _worker = new DeviceWorker();
        _worker.StatusChanged += OnStatusChanged;
        _worker.Start();

        _runner = new SceneRunner(_worker);
        _runner.FrameRendered += OnFrameRendered;
        _runner.RenderError += msg => Dispatcher.UIThread.Post(() => ErrorText = msg);

        _sceneFactory = () => ScenePresets.Clock(color: FgColorHex);
        ReapplyScene();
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

    partial void OnRainbowEnabledChanged(bool value) => ReapplyScene();

    // ---- commands ---------------------------------------------------------

    [RelayCommand]
    private void ApplyBrightness() => TryRun(() => _worker.SetBrightness(SelectedBrightness));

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

    // ---- helpers ----------------------------------------------------------

    private void SetScene(string name, Func<ProfileConfigV2> factory)
    {
        SceneName = name;
        _sceneFactory = factory;
        ReapplyScene();
    }

    private void ReapplyScene()
    {
        TryRun(() =>
        {
            var profile = _sceneFactory();
            if (RainbowEnabled && profile.Regions.Count > 0)
                profile = profile with { Effect = new ForegroundRainbowEffect { Speed = 0.15 } };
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
        try { _runner.Dispose(); } catch { }
        try { _worker.StatusChanged -= OnStatusChanged; _worker.Stop(); } catch { }
    }
}
