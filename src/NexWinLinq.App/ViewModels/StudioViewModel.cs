using NexWinLinq.Core.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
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

/// <summary>A ready-made layout to start from.</summary>
public sealed record StudioTemplate(string Name, IReadOnlyList<BlockState> Blocks);

/// <summary>An item of the "元件" palette.</summary>
public sealed record PaletteItem(BlockKind Kind, string Name, string Sample);

public enum DragMode { Move, ResizeLeft, ResizeRight }

/// <summary>
/// The 設計工作室: blocks laid out on the real 60 + 30 strips. Click a palette item
/// to add a block (it makes room by itself), drag to move, drag an edge to resize.
/// Blocks never overlap — they stop against each other. Every change is
/// previewed at once; nothing reaches the strip until 放到燈條上試試 or 儲存.
/// </summary>
public partial class StudioViewModel : ObservableObject
{
    private static readonly SystemMetricsSnapshot DemoMetrics = new()
    {
        CpuLoadPercent = 42, CpuTempC = 58, GpuLoadPercent = 71, GpuTempC = 64, MemoryUsedPercent = 37, FanRpm = 1200,
    };

    private readonly Compositor _compositor = new();
    private readonly WeekdayLanguage _weekdays;
    private readonly Action<ProfileConfigV2> _tryOnPanel;
    private readonly Func<string, ProfileConfigV2, string?, string?> _saveToLibrary;
    private readonly DispatcherTimer _renderDebounce;
    private readonly DispatcherTimer _commitDebounce;
    private readonly Stack<IReadOnlyList<BlockState>> _undo = new();
    private readonly Stack<IReadOnlyList<BlockState>> _redo = new();
    private IReadOnlyList<BlockState> _baseline = Array.Empty<BlockState>();
    private string? _libraryPath;
    private bool _restoring;

    // drag state
    private StudioBlockViewModel? _dragBlock;
    private DragMode _dragMode;
    private int _grabOffset;

    /// <param name="initial">The design to edit, or null for a new one (starts from a template).</param>
    /// <param name="libraryPath">The 我的畫面 file being edited (saving replaces it), or null.</param>
    /// <param name="saveToLibrary">(name, profile, replacing path) → saved path, or null if it failed.</param>
    public StudioViewModel(ProfileConfigV2? initial, string name, string? libraryPath, WeekdayLanguage weekdays,
        Action<ProfileConfigV2> tryOnPanel, Func<string, ProfileConfigV2, string?, string?> saveToLibrary)
    {
        _weekdays = weekdays;
        _tryOnPanel = tryOnPanel;
        _saveToLibrary = saveToLibrary;
        _libraryPath = libraryPath;
        _designName = name;

        _renderDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        _renderDebounce.Tick += (_, _) => { _renderDebounce.Stop(); Render(); };
        _commitDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _commitDebounce.Tick += (_, _) => { _commitDebounce.Stop(); Commit(); };

        Swatches = new[]
        {
            new SwatchViewModel("#F2A3C3", L.T("Swatch.Sakura")), new SwatchViewModel("#FFFFFF", L.T("Swatch.White")),
            new SwatchViewModel("#F7D77A", L.T("Swatch.Gold")), new SwatchViewModel("#8FD3FF", L.T("Swatch.Sky")),
            new SwatchViewModel("#9CF0B5", L.T("Swatch.Mint")), new SwatchViewModel("#FF8A7A", L.T("Swatch.Coral")),
            new SwatchViewModel("#C9A7FF", L.T("Swatch.Lavender")),
        };

        var start = initial is not null
            ? initial.Regions.Where(r => r.Enabled).Select(r => StudioBlockViewModel.FromRegion(r).Capture()).ToList()
            : Templates[1].Blocks.ToList();                 // a new design starts from 左時鐘・右日期
        Restore(start);
        _baseline = Snapshot();
        NotOnPanel = initial is null;
        Render();
    }

    // ---- content -------------------------------------------------------------------

    public ObservableCollection<StudioBlockViewModel> Blocks { get; } = new();

    [ObservableProperty] private StudioBlockViewModel? _selected;
    [ObservableProperty] private string _designName;
    [ObservableProperty] private Bitmap? _previewLeft;
    [ObservableProperty] private Bitmap? _previewRight;

    /// <summary>The studio has changes the strip is not showing yet.</summary>
    [ObservableProperty] private bool _notOnPanel;

    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _error;

    public bool HasSelection => Selected is not null;
    public IReadOnlyList<SwatchViewModel> Swatches { get; }

    public double CanvasWidth => StudioBlockViewModel.CanvasWidth;
    public double CanvasHeight => StudioBlockViewModel.CanvasHeight;
    public double FirstStripWidth => Matrix900.FirstSegmentColumns * StudioBlockViewModel.Scale;
    public double SecondStripWidth => (Matrix900.MatrixWidth - Matrix900.FirstSegmentColumns) * StudioBlockViewModel.Scale;
    public double StripGap => StudioBlockViewModel.Gap;

    partial void OnSelectedChanged(StudioBlockViewModel? oldValue, StudioBlockViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelection));
        RefreshSwatches();
        RaisePrecise();
    }

    // ---- leaving with unsaved work ---------------------------------------------------------

    /// <summary>Edited since the last save (trying it on the strip is not saving).</summary>
    [ObservableProperty] private bool _hasUnsavedChanges;

    /// <summary>The window asked to close while there were unsaved changes: show the three choices.</summary>
    [ObservableProperty] private bool _confirmingClose;

    /// <summary>Raised when the studio may close now.</summary>
    public event Action? CloseRequested;

    [RelayCommand]
    private void SaveAndClose()
    {
        Save();
        if (!HasUnsavedChanges) CloseRequested?.Invoke();
        else ConfirmingClose = false;              // saving failed: stay, the error is shown
    }

    [RelayCommand]
    private void DiscardAndClose()
    {
        HasUnsavedChanges = false;
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void KeepEditing() => ConfirmingClose = false;

    // ---- templates and palette --------------------------------------------------------

    private static BlockState B(BlockKind kind, int x, int width, string text = "HELLO", MetricKind metric = MetricKind.CpuLoad,
        DateFormat date = DateFormat.DayMonth, IconGlyph icon = IconGlyph.Blossom, string color = "#F2A3C3")
        => new(kind, x, 0, width, Matrix900.MatrixHeight, text, color, HorizontalAlignment.Center, true, false,
            date, metric, icon, 10);

    public IReadOnlyList<StudioTemplate> Templates { get; } = new[]
    {
        new StudioTemplate(L.T("Template.Blank"), Array.Empty<BlockState>()),
        new StudioTemplate(L.T("Template.ClockDate"), new[] { B(BlockKind.Clock, 0, 60), B(BlockKind.Date, 60, 30, color: "#F7D77A") }),
        new StudioTemplate(L.T("Template.Monitor"), new[] { B(BlockKind.Metric, 0, 60), B(BlockKind.Metric, 60, 30, metric: MetricKind.GpuTemp, color: "#F7D77A") }),
        new StudioTemplate(L.T("Template.Marquee"), new[] { B(BlockKind.Marquee, 0, 90, "HELLO SAKURA") }),
        new StudioTemplate(L.T("Template.IconTextClock"), new[] { B(BlockKind.Icon, 0, 10), B(BlockKind.Text, 10, 50, "HELLO"), B(BlockKind.Clock, 60, 30, color: "#F7D77A") }),
    };

    public IReadOnlyList<PaletteItem> Palette { get; } = new[]
    {
        new PaletteItem(BlockKind.Text, L.T("Block.Text"), "ABC"),
        new PaletteItem(BlockKind.Clock, L.T("Block.Clock"), "12:00"),
        new PaletteItem(BlockKind.Date, L.T("Block.Date"), "14.12"),
        new PaletteItem(BlockKind.Marquee, L.T("Block.Marquee"), "A»»"),
        new PaletteItem(BlockKind.Metric, L.T("Block.Metric"), "42%"),
        new PaletteItem(BlockKind.Bar, L.T("Block.Bar"), "▮▮▯"),
        new PaletteItem(BlockKind.Icon, L.T("Block.Icon"), "❀"),
    };

    [RelayCommand]
    private void ApplyTemplate(StudioTemplate template) => Discrete(() =>
    {
        Restore(template.Blocks);
        Selected = Blocks.FirstOrDefault();
        Message = L.F("Studio.TemplateApplied", template.Name);
    });

    /// <summary>Add a block where there is room; if the strip is full, halve the widest block to make room.</summary>
    [RelayCommand]
    private void AddBlock(PaletteItem item) => Discrete(() => AddBlockCore(item));

    private void AddBlockCore(PaletteItem item)
    {
        int width = StudioBlockViewModel.DefaultWidth(item.Kind);
        var (gapStart, gapWidth) = LargestGap();
        StudioBlockViewModel block;
        if (gapWidth >= Math.Min(width, 8))
        {
            block = new StudioBlockViewModel(item.Kind) { DeviceX = gapStart, Width = Math.Min(width, gapWidth) };
        }
        else
        {
            var widest = Blocks.OrderByDescending(b => b.Width).FirstOrDefault();
            if (widest is null || widest.Width < StudioBlockViewModel.MinWidth * 2 + 4)
            {
                Error = L.T("Studio.Full");
                return;
            }
            int half = widest.Width / 2;
            widest.Width -= half;                            // the existing block keeps the left part
            block = new StudioBlockViewModel(item.Kind) { DeviceX = widest.DeviceX + widest.Width, Width = half };
            Message = L.F("Studio.MadeRoom", block.KindName, widest.KindName);
        }
        if (item.Kind == BlockKind.Marquee) block.Text = "HELLO SAKURA";
        Track(block);
        Blocks.Add(block);
        Selected = block;
    }

    private (int Start, int Width) LargestGap()
    {
        var spans = Blocks.Select(b => (b.DeviceX, End: b.DeviceX + b.Width)).OrderBy(s => s.DeviceX).ToList();
        int cursor = 0, bestStart = 0, best = 0;
        foreach (var (x, end) in spans)
        {
            if (x - cursor > best) { best = x - cursor; bestStart = cursor; }
            cursor = Math.Max(cursor, end);
        }
        if (Matrix900.MatrixWidth - cursor > best) { best = Matrix900.MatrixWidth - cursor; bestStart = cursor; }
        return (bestStart, best);
    }

    [RelayCommand]
    private void SelectBlock(StudioBlockViewModel block) => Selected = block;

    [RelayCommand]
    private void DeleteSelected() => Discrete(() =>
    {
        if (Selected is not { } block) return;
        Blocks.Remove(block);
        Selected = Blocks.FirstOrDefault();
        Message = L.F("Studio.Deleted", block.KindName);
    });

    // ---- dragging (columns are device columns) ------------------------------------------

    public void BeginDrag(StudioBlockViewModel block, DragMode mode, int pointerColumn)
    {
        Commit();                                   // whatever came before is its own step
        Selected = block;
        _dragBlock = block;
        _dragMode = mode;
        _grabOffset = pointerColumn - block.DeviceX;
    }

    public void DragTo(int pointerColumn)
    {
        if (_dragBlock is not { } b) return;
        var (minX, maxEnd) = FreeRange(b);
        switch (_dragMode)
        {
            case DragMode.Move:
            {
                int x = Math.Clamp(pointerColumn - _grabOffset, minX, maxEnd - b.Width);
                x = SnapToStrip(x, b.Width, minX, maxEnd);
                b.DeviceX = x;
                break;
            }
            case DragMode.ResizeRight:
            {
                int end = Math.Clamp(pointerColumn + 1, b.DeviceX + StudioBlockViewModel.MinWidth, maxEnd);
                if (Math.Abs(end - Matrix900.FirstSegmentColumns) <= 2 && Matrix900.FirstSegmentColumns <= maxEnd
                    && Matrix900.FirstSegmentColumns - b.DeviceX >= StudioBlockViewModel.MinWidth)
                    end = Matrix900.FirstSegmentColumns;
                b.Width = end - b.DeviceX;
                break;
            }
            case DragMode.ResizeLeft:
            {
                int end = b.DeviceX + b.Width;
                int x = Math.Clamp(pointerColumn, minX, end - StudioBlockViewModel.MinWidth);
                if (Math.Abs(x - Matrix900.FirstSegmentColumns) <= 2 && Matrix900.FirstSegmentColumns >= minX
                    && end - Matrix900.FirstSegmentColumns >= StudioBlockViewModel.MinWidth)
                    x = Matrix900.FirstSegmentColumns;
                b.DeviceX = x;
                b.Width = end - x;
                break;
            }
        }
        ScheduleRender();
    }

    public void EndDrag()
    {
        if (_dragBlock is null) return;
        _dragBlock = null;
        Changed();
        Commit();                                   // one drag = one undo step
    }

    /// <summary>Where a block may be without touching another (blocks sharing any row).</summary>
    private (int MinX, int MaxEnd) FreeRange(StudioBlockViewModel b)
    {
        int minX = 0, maxEnd = Matrix900.MatrixWidth;
        foreach (var o in Blocks)
        {
            if (ReferenceEquals(o, b) || o.Y >= b.Y + b.Height || b.Y >= o.Y + o.Height) continue;
            if (o.DeviceX + o.Width <= b.DeviceX) minX = Math.Max(minX, o.DeviceX + o.Width);
            else if (o.DeviceX >= b.DeviceX + b.Width) maxEnd = Math.Min(maxEnd, o.DeviceX);
        }
        return (minX, maxEnd);
    }

    /// <summary>Edges within two columns of the strip boundary snap onto it, so a block sits inside one strip.</summary>
    private static int SnapToStrip(int x, int width, int minX, int maxEnd)
    {
        int split = Matrix900.FirstSegmentColumns;
        if (Math.Abs(x - split) <= 2 && split + width <= maxEnd) return split;
        if (Math.Abs(x + width - split) <= 2 && split - width >= minX) return split - width;
        return x;
    }

    // ---- precise position (進階) ------------------------------------------------------------

    public decimal PreciseX { get => Selected?.DeviceX ?? 0; set => SetPrecise(x: (int)value); }
    public decimal PreciseWidth { get => Selected?.Width ?? 0; set => SetPrecise(width: (int)value); }
    public decimal PreciseY { get => Selected?.Y ?? 0; set => SetPrecise(y: (int)value); }
    public decimal PreciseHeight { get => Selected?.Height ?? 0; set => SetPrecise(height: (int)value); }

    private void SetPrecise(int? x = null, int? width = null, int? y = null, int? height = null)
    {
        if (Selected is not { } b) return;
        int nx = x ?? b.DeviceX, nw = width ?? b.Width, ny = y ?? b.Y, nh = height ?? b.Height;
        nw = Math.Clamp(nw, StudioBlockViewModel.MinWidth, Matrix900.MatrixWidth);
        nh = Math.Clamp(nh, 1, Matrix900.MatrixHeight);
        nx = Math.Clamp(nx, 0, Matrix900.MatrixWidth - nw);
        ny = Math.Clamp(ny, 0, Matrix900.MatrixHeight - nh);
        bool overlaps = Blocks.Any(o => !ReferenceEquals(o, b)
            && nx < o.DeviceX + o.Width && o.DeviceX < nx + nw && ny < o.Y + o.Height && o.Y < ny + nh);
        if (overlaps)
        {
            Error = L.T("Studio.Overlap");
            RaisePrecise();
            return;
        }
        Discrete(() => { b.DeviceX = nx; b.Width = nw; b.Y = ny; b.Height = nh; });
        RaisePrecise();
    }

    private void RaisePrecise()
    {
        OnPropertyChanged(nameof(PreciseX));
        OnPropertyChanged(nameof(PreciseWidth));
        OnPropertyChanged(nameof(PreciseY));
        OnPropertyChanged(nameof(PreciseHeight));
    }

    // ---- colour -------------------------------------------------------------------------

    [RelayCommand]
    private void PickSwatch(SwatchViewModel swatch)
    {
        if (Selected is not null) Selected.Color = swatch.Hex;
    }

    private void RefreshSwatches()
    {
        foreach (var s in Swatches)
            s.IsSelected = Selected is not null && string.Equals(s.Hex, Selected.Color, StringComparison.OrdinalIgnoreCase);
    }

    // ---- try / save ---------------------------------------------------------------------

    [RelayCommand]
    private void TryOnPanel()
    {
        if (BuildProfile() is not { } profile) return;
        _tryOnPanel(profile);
        NotOnPanel = false;
        Message = L.T("Studio.OnStrip");
    }

    [RelayCommand]
    private void Save()
    {
        if (BuildProfile() is not { } profile) return;
        string name = string.IsNullOrWhiteSpace(DesignName) ? L.T("Library.DefaultName") : DesignName.Trim();
        var saved = _saveToLibrary(name, profile, _libraryPath);
        if (saved is null)
        {
            Error = L.T("Studio.SaveFailed");
            return;
        }
        _libraryPath = saved;                    // later saves update this same item
        NotOnPanel = false;
        HasUnsavedChanges = false;
        Message = L.F("Studio.Saved", name);
    }

    /// <summary>The design as a profile, or null (with a message) if a block cannot be drawn.</summary>
    private ProfileConfigV2? BuildProfile()
    {
        Error = null;
        Render();
        if (Blocks.FirstOrDefault(b => b.HasProblem) is { } bad)
        {
            Selected = bad;
            Error = L.F("Studio.TooNarrow", bad.KindName);
            return null;
        }
        return new ProfileConfigV2 { Regions = Regions(Blocks) };
    }

    private IReadOnlyList<RegionConfig> Regions(IEnumerable<StudioBlockViewModel> blocks)
        => blocks.Select((b, i) => b.ToRegion($"block{i + 1}", _weekdays)).ToList();

    // ---- preview ----------------------------------------------------------------------------

    private void ScheduleRender()
    {
        _renderDebounce.Stop();
        _renderDebounce.Start();
    }

    /// <summary>
    /// Draw the design. Each block is first checked on its own, so one block that is
    /// too narrow for its content is marked (red) instead of breaking the whole preview.
    /// </summary>
    private void Render()
    {
        var good = new List<StudioBlockViewModel>();
        foreach (var b in Blocks)
        {
            try
            {
                _compositor.Render(new ProfileConfigV2 { Regions = new[] { b.ToRegion("probe", _weekdays) } },
                    DateTimeOffset.Now, 0, DemoMetrics);
                b.Problem = null;
                good.Add(b);
            }
            catch
            {
                b.Problem = L.T("Studio.Problem");
            }
        }
        try
        {
            var frame = _compositor.Render(new ProfileConfigV2 { Regions = Regions(good) }, DateTimeOffset.Now, 0, DemoMetrics)
                .DeviceFramebuffer;
            PreviewLeft = FramePreview.ToBitmap(frame, 0, Matrix900.FirstSegmentColumns);
            PreviewRight = FramePreview.ToBitmap(frame, Matrix900.FirstSegmentColumns,
                Matrix900.MatrixWidth - Matrix900.FirstSegmentColumns);
        }
        catch (Exception ex)
        {
            Error = L.F("Studio.PreviewFailed", ex.Message);
        }
    }

    // ---- change tracking, undo and redo --------------------------------------------------

    public bool CanUndo => _undo.Count > 0 || !SameAs(_baseline);
    public bool CanRedo => _redo.Count > 0;

    private void Track(StudioBlockViewModel block) => block.PropertyChanged += OnBlockChanged;

    private void OnBlockChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_restoring || e.PropertyName is nameof(StudioBlockViewModel.IsSelected) or nameof(StudioBlockViewModel.Problem)
            or nameof(StudioBlockViewModel.HasProblem)) return;
        if (e.PropertyName == nameof(StudioBlockViewModel.Color)) RefreshSwatches();
        if (e.PropertyName is nameof(StudioBlockViewModel.DeviceX) or nameof(StudioBlockViewModel.Width)
            or nameof(StudioBlockViewModel.Y) or nameof(StudioBlockViewModel.Height)) RaisePrecise();
        if (_dragBlock is not null) return;      // a drag commits once, when it ends
        Changed();
    }

    private void Changed()
    {
        if (_restoring) return;
        NotOnPanel = true;
        HasUnsavedChanges = true;
        ScheduleRender();
        _commitDebounce.Stop();
        _commitDebounce.Start();
        OnPropertyChanged(nameof(CanUndo));
    }

    /// <summary>
    /// A click-sized action (add, delete, template, precise position) is exactly one
    /// undo step: close the burst before it, apply it, and record it at once. Only
    /// continuous edits — typing, dragging a colour — are grouped by the debounce.
    /// </summary>
    private void Discrete(Action action)
    {
        Commit();
        action();
        Changed();
        Commit();
    }

    private IReadOnlyList<BlockState> Snapshot() => Blocks.Select(b => b.Capture()).ToList();

    private bool SameAs(IReadOnlyList<BlockState> states) => states.SequenceEqual(Snapshot());

    /// <summary>Record the state before the latest burst of changes as one undo step.</summary>
    private void Commit()
    {
        _commitDebounce.Stop();
        if (SameAs(_baseline)) return;
        _undo.Push(_baseline);
        _redo.Clear();
        _baseline = Snapshot();
        RaiseUndo();
    }

    [RelayCommand]
    private void Undo()
    {
        Commit();
        if (_undo.Count == 0) return;
        _redo.Push(_baseline);
        _baseline = _undo.Pop();
        Restore(_baseline);
        AfterHistoryMove(L.T("Studio.Undone"));
    }

    [RelayCommand]
    private void Redo()
    {
        Commit();
        if (_redo.Count == 0) return;
        _undo.Push(_baseline);
        _baseline = _redo.Pop();
        Restore(_baseline);
        AfterHistoryMove(L.T("Studio.Redone"));
    }

    private void AfterHistoryMove(string message)
    {
        Message = message;
        Error = null;
        NotOnPanel = true;
        HasUnsavedChanges = true;
        RaiseUndo();
        Render();
    }

    private void RaiseUndo()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    private void Restore(IReadOnlyList<BlockState> states)
    {
        _restoring = true;
        try
        {
            int? selectedIndex = Selected is null ? null : Blocks.IndexOf(Selected);
            foreach (var b in Blocks) b.PropertyChanged -= OnBlockChanged;
            Blocks.Clear();
            foreach (var s in states)
            {
                var block = StudioBlockViewModel.FromState(s);
                Track(block);
                Blocks.Add(block);
            }
            Selected = selectedIndex is int i && i >= 0 && i < Blocks.Count ? Blocks[i] : Blocks.FirstOrDefault();
            RaisePrecise();
        }
        finally { _restoring = false; }
    }
}
