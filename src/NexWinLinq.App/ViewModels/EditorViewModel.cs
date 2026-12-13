using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.App.Imaging;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.App.ViewModels;

/// <summary>
/// The free-layout editor: a collection of regions placed on the 90×10 canvas,
/// each with a widget, composed live into a local preview (no device traffic
/// until Apply). Save/Load use the same schema-v2 JSON as everywhere else.
/// </summary>
public partial class EditorViewModel : ObservableObject
{
    // Demo metrics so metric widgets render meaningfully in the editor preview.
    private static readonly SystemMetricsSnapshot DemoMetrics = new()
    {
        CpuLoadPercent = 42, CpuTempC = 58, GpuLoadPercent = 71, GpuTempC = 64,
        MemoryUsedPercent = 37, FanRpm = 1200,
    };

    private readonly Compositor _compositor = new();
    private readonly Action<ProfileConfigV2> _apply;
    private readonly Func<ProfileConfigV2> _getCurrent;
    private readonly DispatcherTimer _debounce;

    public EditorViewModel(Action<ProfileConfigV2> apply, Func<ProfileConfigV2> getCurrent)
    {
        _apply = apply;
        _getCurrent = getCurrent;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); RebuildPreview(); };

        Regions.CollectionChanged += OnRegionsChanged;
        LoadCurrent();
    }

    public ObservableCollection<RegionItemViewModel> Regions { get; } = new();

    public Func<Task<string?>>? RequestOpenPath { get; set; }
    public Func<string, Task<string?>>? RequestSavePath { get; set; }

    [ObservableProperty] private string _canvasColor = "#000000";
    [ObservableProperty] private Bitmap? _editorPreview;
    [ObservableProperty] private string? _editorError;
    [ObservableProperty] private string _editorStatus = "";

    partial void OnCanvasColorChanged(string value) => ScheduleRebuild();

    // ---- commands ---------------------------------------------------------

    [RelayCommand]
    private void AddRegion()
    {
        var item = new RegionItemViewModel
        {
            Id = $"region{Regions.Count + 1}",
            X = 0, Y = 0, Width = Matrix900.MatrixWidth, Height = Matrix900.MatrixHeight,
        };
        Regions.Add(item);
    }

    [RelayCommand]
    private void RemoveRegion(RegionItemViewModel? item)
    {
        if (item is not null) Regions.Remove(item);
    }

    [RelayCommand]
    private void LoadCurrent()
    {
        try { Populate(_getCurrent()); }
        catch (Exception ex) { EditorError = ex.Message; }
    }

    [RelayCommand]
    private void ApplyToPanel()
    {
        try
        {
            var profile = BuildProfile();
            _apply(profile);
            EditorError = null;
            EditorStatus = $"Applied {profile.Regions.Count} region(s) to the panel.";
        }
        catch (Exception ex) { EditorError = ex.Message; }
    }

    [RelayCommand]
    private async Task SaveLayout()
    {
        if (RequestSavePath is null) return;
        try
        {
            var json = ProfileSerializer.Serialize(BuildProfile());
            string? path = await RequestSavePath("layout.nexprofile.json");
            if (path is null) return;
            await File.WriteAllTextAsync(path, json);
            EditorError = null;
            EditorStatus = $"Saved to {Path.GetFileName(path)}.";
        }
        catch (Exception ex) { EditorError = $"Save failed: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task LoadLayout()
    {
        if (RequestOpenPath is null) return;
        try
        {
            string? path = await RequestOpenPath();
            if (path is null) return;
            string json = await File.ReadAllTextAsync(path);
            Populate(ProfileSerializer.Deserialize(json));
            EditorError = null;
            EditorStatus = $"Loaded {Path.GetFileName(path)}.";
        }
        catch (Exception ex) { EditorError = $"Load failed: {ex.Message}"; }
    }

    // ---- preview / profile ------------------------------------------------

    private ProfileConfigV2 BuildProfile()
    {
        var regions = Regions.Select(r => r.ToRegionConfig()).ToList();
        var profile = new ProfileConfigV2
        {
            Canvas = new CanvasConfig { BackgroundColor = string.IsNullOrWhiteSpace(CanvasColor) ? "#000000" : CanvasColor },
            Regions = regions,
        };
        profile.Validate();   // throws on overlap / out-of-bounds — surfaced to the user
        return profile;
    }

    private void RebuildPreview()
    {
        try
        {
            var profile = BuildProfile();
            var result = _compositor.Render(profile, DateTimeOffset.Now, 0, DemoMetrics);
            EditorPreview = FramePreview.ToBitmap(result.DeviceFramebuffer);
            EditorError = null;
        }
        catch (Exception ex)
        {
            EditorError = ex.Message;   // keep the last good preview
        }
    }

    private void Populate(ProfileConfigV2 profile)
    {
        foreach (var item in Regions) item.PropertyChanged -= OnRegionItemChanged;
        Regions.CollectionChanged -= OnRegionsChanged;
        Regions.Clear();
        CanvasColor = profile.Canvas.BackgroundColor;
        foreach (var r in profile.Regions)
        {
            var vm = RegionItemViewModel.FromRegionConfig(r);
            vm.PropertyChanged += OnRegionItemChanged;
            Regions.Add(vm);
        }
        Regions.CollectionChanged += OnRegionsChanged;
        RebuildPreview();
    }

    // ---- change tracking --------------------------------------------------

    private void OnRegionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (RegionItemViewModel r in e.OldItems) r.PropertyChanged -= OnRegionItemChanged;
        if (e.NewItems is not null)
            foreach (RegionItemViewModel r in e.NewItems) r.PropertyChanged += OnRegionItemChanged;
        ScheduleRebuild();
    }

    private void OnRegionItemChanged(object? sender, PropertyChangedEventArgs e) => ScheduleRebuild();

    private void ScheduleRebuild()
    {
        _debounce.Stop();
        _debounce.Start();
    }
}
