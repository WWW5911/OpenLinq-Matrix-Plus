using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.App.Imaging;
using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Fonts;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

/// <summary>
/// The main screen: pick a card and it is on the panel; adjust it and the change
/// is on the panel at once — there is no "apply". Owns the device worker, the
/// scene loop and the animation player, and remembers every choice in
/// <see cref="AppSettings"/> so the next start (or the tray runner) continues it.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private static readonly IBrush Green = new SolidColorBrush(Color.Parse("#8FE3A8"));
    private static readonly IBrush Amber = new SolidColorBrush(Color.Parse("#F7D77A"));
    private static readonly IBrush GreenBg = new SolidColorBrush(Color.Parse("#1F3A2A"));
    private static readonly IBrush AmberBg = new SolidColorBrush(Color.Parse("#3B2A12"));

    private readonly DeviceWorker _worker;
    private readonly SceneRunner _runner;
    private readonly AnimationPlayer _animPlayer;
    private readonly ISystemMetricsProvider _metrics;
    private readonly Compositor _thumbCompositor = new();
    private readonly Dictionary<string, FrameAnimation> _animations = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _applyDebounce;
    private readonly DispatcherTimer _brightnessDebounce;
    private readonly DispatcherTimer _saveDebounce;
    private readonly DispatcherTimer _tick;

    private AppSettings _settings;
    private SceneSelection _selection;
    private ProfileConfigV2? _customProfile;      // a design applied from the designer, not a card
    private bool _loading;                        // copying the selection into the controls: don't re-apply
    private bool _runnerPausedForAnimation;
    private int? _lastAppliedBrightness;
    private DateTime? _unavailableSince = DateTime.UtcNow;
    private long _renderCount;

    private readonly bool _sandbox;

    /// <summary>Screenshot / self-test run: nothing outside the process (registry, files) is touched.</summary>
    public bool IsSandboxed => _sandbox;
    private readonly SceneLibrary _library;

    /// <summary>Set by the View: pick a file to open / a place to save (null if cancelled).</summary>
    public Func<System.Threading.Tasks.Task<string?>>? RequestOpenPath { get; set; }
    public Func<string, System.Threading.Tasks.Task<string?>>? RequestSavePath { get; set; }

    public string LibraryFolder => _library.Folder;

    /// <param name="sandbox">
    /// For self-tests and screenshots: never open the real device and never read or
    /// write the person's settings, so a test run cannot change their panel.
    /// </param>
    public MainViewModel(ISystemMetricsProvider? metrics = null, bool sandbox = false)
    {
        _sandbox = sandbox;
        _metrics = metrics ?? NullSystemMetricsProvider.Instance;
        _settings = sandbox ? new AppSettings() : AppSettingsStore.Load();
        _selection = _settings.Scene;

        string? sandboxLibrary = sandbox ? Path.Combine(Path.GetTempPath(), "nexwinlinq-sandbox-library") : null;
        if (sandboxLibrary is not null) { try { Directory.Delete(sandboxLibrary, true); } catch { } }   // start empty
        _library = new SceneLibrary(sandboxLibrary);

        _worker = sandbox ? new DeviceWorker(() => Array.Empty<Matrix900DeviceHandle>()) : new DeviceWorker();
        _worker.StatusChanged += OnStatusChanged;
        _worker.Start();

        _runner = new SceneRunner(_worker, _metrics);
        _runner.FrameRendered += OnFrameRendered;
        _runner.RenderError += msg => Dispatcher.UIThread.Post(() => ShowRenderError(msg));

        _animPlayer = new AnimationPlayer(_worker);
        _animPlayer.FrameReady += OnAnimationFrame;

        _applyDebounce = Debounce(180, ApplySelection);
        _brightnessDebounce = Debounce(250, SendBrightness);
        _saveDebounce = Debounce(1000, SaveSettings);
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => OnTick();
        _tick.Start();

        Swatches = new[]
        {
            new SwatchViewModel("#F2A3C3", L.T("Swatch.Sakura")), new SwatchViewModel("#FFFFFF", L.T("Swatch.White")),
            new SwatchViewModel("#F7D77A", L.T("Swatch.Gold")), new SwatchViewModel("#8FD3FF", L.T("Swatch.Sky")),
            new SwatchViewModel("#9CF0B5", L.T("Swatch.Mint")), new SwatchViewModel("#FF8A7A", L.T("Swatch.Coral")),
            new SwatchViewModel("#C9A7FF", L.T("Swatch.Lavender")),
        };
        DateOptions = new[]
        {
            new DateOptionViewModel(DateFormat.DayMonthFullYear, L.T("Date.DMY"), OnDatePicked),
            new DateOptionViewModel(DateFormat.DayMonthShortYear, L.T("Date.DMYShort"), OnDatePicked),
            new DateOptionViewModel(DateFormat.DayMonth, L.T("Date.DM"), OnDatePicked),
            new DateOptionViewModel(DateFormat.WeekdayDayMonth, L.T("Date.WeekdayDM"), OnDatePicked),
        };

        UpdatePreview(new byte[Matrix900.FrameSize]);
        RebuildCards();

        Brightness = _settings.Brightness ?? 60;
        if (_settings.Brightness is int saved) { _lastAppliedBrightness = saved; TrySend(() => _worker.SetBrightness(saved)); }

        var start = FindCard(_selection) ?? Cards.First();
        SelectCard(start);
        StartControl();                     // an AI assistant (MCP) may now send designs
    }

    // ---- gallery ----------------------------------------------------------

    public ObservableCollection<SceneCardViewModel> Cards { get; } = new();

    [ObservableProperty] private SceneCardViewModel? _selectedCard;
    [ObservableProperty] private string _previewTitle = "";

    /// <summary>The kind the adjust panel is showing; null for a design from the designer.</summary>
    [ObservableProperty] private SceneKind? _selectedKind;

    /// <summary>
    /// Raised when the person wants the 設計工作室 (the View opens it). The argument is
    /// true for a brand-new design, false to edit what is selected.
    /// </summary>
    public event Action<bool>? DesignerRequested;

    /// <summary>Raised when the app must exit without asking (e.g. it relaunched itself elevated).</summary>
    public event Action? ExitRequested;

    /// <summary>Built-in cards, then "我的畫面", then 全黑 and the design card. Keeps the selection highlighted.</summary>
    private void RebuildCards()
    {
        Cards.Clear();
        foreach (var entry in SceneCatalog.AllEntries(_library))
            Cards.Add(new SceneCardViewModel(entry.Kind, entry.Title, entry.Subtitle, entry.Path,
                isLibraryItem: _library.Contains(entry.Path)));
        Cards.Add(new SceneCardViewModel(SceneKind.Design, L.T("Main.AddCard"), "", isAddCard: true));
        foreach (var card in Cards)
        {
            RenderThumbnail(card);
            card.IsSelected = _customProfile is null && SelectedCard is not null
                && card.Kind == SelectedCard.Kind && card.Path == SelectedCard.Path && card.IsSceneCard;
        }
        if (Cards.FirstOrDefault(c => c.IsSelected) is { } same) SelectedCard = same;
    }

    private SceneCardViewModel? FindCard(SceneSelection s)
    {
        var scene = Cards.Where(c => c.IsSceneCard).ToList();
        var found = SceneCatalog.Find(scene.Select(c => new SceneEntry(c.Kind, c.Title, c.Subtitle, c.Path)).ToList(), s);
        return found is null ? null : scene.FirstOrDefault(c => c.Kind == found.Kind && c.Path == found.Path);
    }

    [RelayCommand]
    private void SelectCard(SceneCardViewModel? card)
    {
        if (card is null) return;
        if (card.IsAddCard) { DesignerRequested?.Invoke(true); return; }

        Notice = null;
        ConfirmingDelete = false;
        RenameText = card.Title;
        _customProfile = null;
        if (!ReferenceEquals(card, SelectedCard) && (_animPlayer.IsPlaying || _animPlayer.IsPaused))
            _animPlayer.Stop();             // a different card starts fresh (the scene loop stays paused until needed)
        foreach (var c in Cards) c.IsSelected = ReferenceEquals(c, card);
        SelectedCard = card;
        SelectedKind = card.Kind;
        PreviewTitle = card.Title;
        _selection = _selection with { Kind = card.Kind, Path = card.Path };
        LoadControlsFromSelection();
        ApplySelection();
        ScheduleSave();
    }

    // ---- adjust panel: shared colour + rainbow ----------------------------

    public IReadOnlyList<SwatchViewModel> Swatches { get; }

    [ObservableProperty] private string _activeColor = SceneCatalog.DefaultColor;
    [ObservableProperty] private Color _activeColorValue = Color.Parse(SceneCatalog.DefaultColor);
    [ObservableProperty] private bool _activeRainbow;

    public bool ShowColorSection => SelectedKind is SceneKind.Clock or SceneKind.Date or SceneKind.Text or SceneKind.Solid or SceneKind.Metrics;
    public bool ShowRainbow => SelectedKind is SceneKind.Clock or SceneKind.Date or SceneKind.Text;

    partial void OnSelectedKindChanged(SceneKind? value)
    {
        OnPropertyChanged(nameof(ShowColorSection));
        OnPropertyChanged(nameof(ShowRainbow));
        OnPropertyChanged(nameof(IsCustomDesign));
        OnPropertyChanged(nameof(IsLibraryDesign));
    }

    partial void OnSelectedCardChanged(SceneCardViewModel? value) => OnPropertyChanged(nameof(IsLibraryItemSelected));

    // ---- 我的畫面 (library) ------------------------------------------------

    /// <summary>A short success message for the person ("已加入「我的畫面」…").</summary>
    [ObservableProperty] private string? _notice;
    [ObservableProperty] private string _renameText = "";
    [ObservableProperty] private bool _confirmingDelete;

    public bool IsLibraryItemSelected => SelectedCard?.IsLibraryItem == true;
    public bool IsLibraryDesign => SelectedKind == SceneKind.Design;

    /// <summary>One import for everything: the file's kind is recognised from its content.</summary>
    [RelayCommand]
    private async System.Threading.Tasks.Task Import()
    {
        if (RequestOpenPath is null) return;
        string? path = await RequestOpenPath();
        if (path is null) return;
        try
        {
            var entry = _library.Import(path);
            RebuildCards();
            if (Cards.FirstOrDefault(c => c.Path == entry.Path) is { } card) SelectCard(card);
            Notice = L.F("Main.Imported", entry.Title);
        }
        catch (SceneLibrary.ImportException ex) { ErrorText = ex.Message; }
        catch (Exception ex) { ErrorText = L.T("Main.ImportFailed"); LastError = ex.ToString(); }
    }

    [RelayCommand]
    private void Rename()
    {
        if (SelectedCard is not { IsLibraryItem: true } card || string.IsNullOrWhiteSpace(RenameText)) return;
        try
        {
            var renamed = _library.Rename(new SceneEntry(card.Kind, card.Title, card.Subtitle, card.Path), RenameText);
            _selection = _selection with { Path = renamed.Path };     // same content: no need to re-apply
            SelectedCard = null;
            RebuildCards();
            if (Cards.FirstOrDefault(c => c.Path == renamed.Path) is { } now)
            {
                now.IsSelected = true;
                SelectedCard = now;
                PreviewTitle = now.Title;
                RenameText = now.Title;
            }
            Notice = L.T("Main.Renamed");
            ScheduleSave();
        }
        catch (Exception ex) { ErrorText = ex.Message; }
    }

    /// <summary>Save a copy somewhere (to send to a friend).</summary>
    [RelayCommand]
    private async System.Threading.Tasks.Task Share()
    {
        if (SelectedCard is not { IsLibraryItem: true, Path: { } source } card || RequestSavePath is null) return;
        string? target = await RequestSavePath($"{card.Title}.json");
        if (target is null) return;
        try
        {
            File.Copy(source, target, overwrite: true);
            Notice = L.F("Main.Shared", Path.GetFileName(target));
        }
        catch (Exception ex) { ErrorText = L.T("Main.SaveFailed"); LastError = ex.ToString(); }
    }

    /// <summary>Delete asks once more first (ConfirmingDelete), so a slip of the mouse loses nothing.</summary>
    [RelayCommand]
    private void Delete() => ConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => ConfirmingDelete = false;

    [RelayCommand]
    private void ConfirmDelete()
    {
        ConfirmingDelete = false;
        if (SelectedCard is not { IsLibraryItem: true } card) return;
        try
        {
            if (_animPlayer.IsPlaying || _animPlayer.IsPaused) _animPlayer.Stop();
            _library.Delete(new SceneEntry(card.Kind, card.Title, card.Subtitle, card.Path));
            if (card.Path is not null) _animations.Remove(card.Path);
            SelectedCard = null;
            RebuildCards();
            SelectCard(Cards.First());
            Notice = L.F("Main.Deleted", card.Title);
        }
        catch (Exception ex) { ErrorText = ex.Message; }
    }

    public bool IsCustomDesign => SelectedKind is null;

    [RelayCommand]
    private void PickSwatch(SwatchViewModel swatch) => ActiveColor = swatch.Hex;

    partial void OnActiveColorChanged(string value)
    {
        foreach (var s in Swatches) s.IsSelected = string.Equals(s.Hex, value, StringComparison.OrdinalIgnoreCase);
        if (Color.TryParse(value, out var c) && c != ActiveColorValue) ActiveColorValue = c;
        if (_loading) return;
        _selection = SelectedKind switch
        {
            SceneKind.Clock => _selection with { Clock = _selection.Clock with { Color = value } },
            SceneKind.Date => _selection with { Date = _selection.Date with { Color = value } },
            SceneKind.Text => _selection with { Text = _selection.Text with { Color = value } },
            SceneKind.Solid => _selection with { Solid = _selection.Solid with { Color = value } },
            SceneKind.Metrics => _selection with { Metrics = _selection.Metrics with { Color = value } },
            _ => _selection,
        };
        Changed();
    }

    partial void OnActiveColorValueChanged(Color value)
    {
        string hex = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
        if (!string.Equals(hex, ActiveColor, StringComparison.OrdinalIgnoreCase)) ActiveColor = hex;
    }

    partial void OnActiveRainbowChanged(bool value)
    {
        if (_loading) return;
        _selection = SelectedKind switch
        {
            SceneKind.Clock => _selection with { Clock = _selection.Clock with { Rainbow = value } },
            SceneKind.Date => _selection with { Date = _selection.Date with { Rainbow = value } },
            SceneKind.Text => _selection with { Text = _selection.Text with { Rainbow = value } },
            _ => _selection,
        };
        Changed();
    }

    // ---- clock --------------------------------------------------------------

    [ObservableProperty] private bool _hour24 = true;
    [ObservableProperty] private bool _showSeconds;

    public bool Hour12
    {
        get => !Hour24;
        set { if (value) Hour24 = false; }
    }

    partial void OnHour24Changed(bool value)
    {
        OnPropertyChanged(nameof(Hour12));
        if (_loading) return;
        _selection = _selection with { Clock = _selection.Clock with { Hour24 = value } };
        Changed();
    }

    partial void OnShowSecondsChanged(bool value)
    {
        if (_loading) return;
        _selection = _selection with { Clock = _selection.Clock with { ShowSeconds = value } };
        Changed();
    }

    // ---- date ---------------------------------------------------------------

    public IReadOnlyList<DateOptionViewModel> DateOptions { get; }

    private void OnDatePicked(DateOptionViewModel option)
    {
        foreach (var o in DateOptions) if (!ReferenceEquals(o, option)) o.IsSelected = false;
        if (_loading) return;
        _selection = _selection with { Date = _selection.Date with { Format = option.Format } };
        Changed();
    }

    private void RefreshDateSamples()
    {
        var now = DateTime.Now;
        foreach (var o in DateOptions) o.Sample = WidgetRenderers.FormatDate(now, o.Format, _settings.WeekdayLanguage);
    }

    // ---- text ---------------------------------------------------------------

    [ObservableProperty] private string _textContent = "SAKURA";
    [ObservableProperty] private bool _marquee;
    [ObservableProperty] private HorizontalAlignment _textAlignment = HorizontalAlignment.Center;
    [ObservableProperty] private string? _textUnsupportedHint;
    [ObservableProperty] private bool _textLowercaseHint;
    [ObservableProperty] private bool _textTooLong;

    public bool AlignLeft { get => TextAlignment == HorizontalAlignment.Start; set { if (value) TextAlignment = HorizontalAlignment.Start; } }
    public bool AlignCenter { get => TextAlignment == HorizontalAlignment.Center; set { if (value) TextAlignment = HorizontalAlignment.Center; } }
    public bool AlignRight { get => TextAlignment == HorizontalAlignment.End; set { if (value) TextAlignment = HorizontalAlignment.End; } }

    partial void OnTextContentChanged(string value)
    {
        UpdateTextHints();
        if (_loading) return;
        _selection = _selection with { Text = _selection.Text with { Content = value } };
        Changed();
    }

    partial void OnMarqueeChanged(bool value)
    {
        UpdateTextHints();
        if (_loading) return;
        _selection = _selection with { Text = _selection.Text with { Marquee = value } };
        Changed();
    }

    partial void OnTextAlignmentChanged(HorizontalAlignment value)
    {
        OnPropertyChanged(nameof(AlignLeft));
        OnPropertyChanged(nameof(AlignCenter));
        OnPropertyChanged(nameof(AlignRight));
        if (_loading) return;
        _selection = _selection with { Text = _selection.Text with { Alignment = value } };
        Changed();
    }

    [RelayCommand]
    private void UseMarquee() => Marquee = true;

    private void UpdateTextHints()
    {
        var a = TextSupport.Analyze(TextContent ?? "");
        TextUnsupportedHint = a.HasUnsupported
            ? L.F("Main.Unsupported", a.Unsupported, TextSupport.SupportedSymbols)
            : null;
        TextLowercaseHint = a.HadLowercase;
        TextTooLong = !Marquee && !TextSupport.FitsWidth(a.Displayable.Trim());
    }

    // ---- system monitor -------------------------------------------------------

    [ObservableProperty] private bool _metricCpuLoad;
    [ObservableProperty] private bool _metricCpuTemp;
    [ObservableProperty] private bool _metricGpuTemp;
    [ObservableProperty] private bool _metricMemory;
    [ObservableProperty] private bool _tooManyMetrics;

    /// <summary>Temperatures and fans need an elevated process; say so instead of showing a bare "--".</summary>
    public bool ShowAdminHint { get; } = !IsElevated();

    partial void OnMetricCpuLoadChanged(bool value) => MetricsChanged();
    partial void OnMetricCpuTempChanged(bool value) => MetricsChanged();
    partial void OnMetricGpuTempChanged(bool value) => MetricsChanged();
    partial void OnMetricMemoryChanged(bool value) => MetricsChanged();

    private void MetricsChanged()
    {
        var chosen = new List<MetricKind>();
        if (MetricCpuLoad) chosen.Add(MetricKind.CpuLoad);
        if (MetricCpuTemp) chosen.Add(MetricKind.CpuTemp);
        if (MetricGpuTemp) chosen.Add(MetricKind.GpuTemp);
        if (MetricMemory) chosen.Add(MetricKind.MemoryUsed);
        TooManyMetrics = chosen.Count > SceneCatalog.MaxMetrics;
        if (_loading) return;
        _selection = _selection with { Metrics = _selection.Metrics with { Metrics = chosen.ToArray() } };
        Changed();
    }

    /// <summary>Raised to reopen the app (e.g. after the interface language changed).</summary>
    public event Action? RestartRequested;

    public void RequestRestart()
    {
        if (_sandbox) return;
        SaveSettings();
        RestartRequested?.Invoke();
    }

    [RelayCommand]
    private void RestartAsAdmin()
    {
        try
        {
            SaveSettings();
            try { SessionStore.Save(CaptureSession()); } catch { }
            var psi = new ProcessStartInfo(Environment.ProcessPath!, Background.BackgroundHost.RestoreArgument)
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            Process.Start(psi);
            ExitRequested?.Invoke();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            ErrorText = L.T("Main.AdminCancelled");
        }
    }

    // ---- animation ------------------------------------------------------------

    [ObservableProperty] private bool _animationPlaying = true;
    [ObservableProperty] private double _animationFps = 1.0;
    [ObservableProperty] private bool _animationMirror;

    public double MinAnimationFps => SceneCatalog.MinAnimationFps;
    public double MaxAnimationFps => SceneCatalog.MaxAnimationFps;
    public string PlayPauseLabel => AnimationPlaying ? L.T("Main.Pause") : L.T("Main.Resume");
    public string AnimationSpeedText => AnimationFps <= 0
        ? L.T("Main.SpeedHold")
        : L.F("Main.SpeedValue", AnimationFps,
              AnimationFps <= SceneCatalog.StableAnimationFps ? L.T("Main.SpeedStable") : L.T("Main.SpeedMayStall"));

    partial void OnAnimationPlayingChanged(bool value) => OnPropertyChanged(nameof(PlayPauseLabel));

    partial void OnAnimationFpsChanged(double value)
    {
        OnPropertyChanged(nameof(AnimationSpeedText));
        if (_loading) return;
        _selection = _selection with { AnimationFps = Math.Round(value, 1) };
        Changed();
    }

    partial void OnAnimationMirrorChanged(bool value)
    {
        if (_loading) return;
        _selection = _selection with { AnimationMirror = value };
        Changed();
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (_animPlayer.IsPlaying) { _animPlayer.Pause(); AnimationPlaying = false; }
        else if (_animPlayer.IsPaused) { _animPlayer.Resume(); AnimationPlaying = true; }
        else { ApplySelection(); }
    }

    // ---- brightness -------------------------------------------------------------

    [ObservableProperty] private double _brightness = 60;

    /// <summary>The preview dims with the brightness slider, as the strip does.</summary>
    public double PreviewOpacity => 0.35 + 0.65 * Math.Clamp(Brightness, 0, 100) / 100.0;

    partial void OnBrightnessChanged(double value)
    {
        OnPropertyChanged(nameof(PreviewOpacity));
        _brightnessDebounce.Stop();
        _brightnessDebounce.Start();
    }

    private void SendBrightness()
    {
        int pct = Math.Clamp((int)Math.Round(Brightness), 1, 100);
        if (_lastAppliedBrightness == pct) return;
        if (TrySend(() => _worker.SetBrightness(pct)))
        {
            _lastAppliedBrightness = pct;
            _settings = _settings with { Brightness = pct };
            ScheduleSave();
        }
    }

    // ---- connection -------------------------------------------------------------

    [ObservableProperty] private string _connectionText = L.T("Conn.Searching");
    [ObservableProperty] private IBrush _connectionBrush = Amber;
    [ObservableProperty] private IBrush _connectionBackground = AmberBg;
    [ObservableProperty] private bool _showNotFoundBanner;
    private bool _deviceAvailable;

    [RelayCommand]
    private void RetrySearch()
    {
        _unavailableSince = DateTime.UtcNow;
        UpdateConnection();
        _worker.RetryNow();
    }

    /// <summary>
    /// Documentation images only: make a sandboxed screen look connected. Nothing is
    /// sent anywhere; ignored outside the sandbox.
    /// </summary>
    public void PresentAsConnectedForImages()
    {
        if (!_sandbox) return;
        _presentConnected = true;
        UpdateConnection();
    }

    private bool _presentConnected;

    private void UpdateConnection()
    {
        if (_deviceAvailable || _presentConnected)
        {
            ConnectionText = L.T("Conn.Connected");
            ConnectionBrush = Green;
            ConnectionBackground = GreenBg;
            ShowNotFoundBanner = false;
            return;
        }
        bool searching = _unavailableSince is { } since && DateTime.UtcNow - since < TimeSpan.FromSeconds(4);
        ConnectionText = searching ? L.T("Conn.Searching") : L.T("Conn.NotFound");
        ConnectionBrush = Amber;
        ConnectionBackground = AmberBg;
        ShowNotFoundBanner = !searching;
    }

    // ---- preview, errors and the debug panel ----------------------------------

    /// <summary>The preview, split like the real strip: the 60-column and the 30-column segment.</summary>
    [ObservableProperty] private Bitmap? _previewLeft;
    [ObservableProperty] private Bitmap? _previewRight;
    [ObservableProperty] private string? _errorText;

    /// <summary>Debug panel (kept on purpose): what the renderer and the device worker are doing.</summary>
    [ObservableProperty] private string _renderInfo = "";
    [ObservableProperty] private string _detailStats = "";
    [ObservableProperty] private string? _devicePath;
    [ObservableProperty] private string? _lastError;

    private void ShowRenderError(string? raw)
    {
        LastError = raw;
        ErrorText = raw switch
        {
            null => null,
            "UnsupportedGlyph" => L.T("Render.UnsupportedGlyph"),
            "ContentTooWide" => L.T("Render.TooWide"),
            "ContentTooTall" => L.T("Render.TooTall"),
            _ => L.T("Render.Failed"),
        };
    }

    // ---- applying ---------------------------------------------------------------

    private void Changed()
    {
        _applyDebounce.Stop();
        _applyDebounce.Start();
        ScheduleSave();
    }

    /// <summary>Put the current selection on the panel (and re-draw its card thumbnail).</summary>
    private void ApplySelection() => ApplySelection(startFrame: 0, startPaused: false);

    private void ApplySelection(int startFrame, bool startPaused)
    {
        try
        {
            ErrorText = null;
            if (_customProfile is not null)
            {
                StopAnimation();
                _runner.SetProfile(_customProfile);
                return;
            }
            if (_selection.Kind == SceneKind.Animation)
            {
                PlayAnimation(startFrame, startPaused);
            }
            else
            {
                StopAnimation();
                _runner.SetProfile(SceneCatalog.Build(_selection, _settings.WeekdayLanguage) ?? ScenePresets.Blank());
            }
            if (SelectedCard is not null) RenderThumbnail(SelectedCard);
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();
            ErrorText = L.T("Render.Failed");
        }
    }

    private void PlayAnimation(int startFrame, bool startPaused)
    {
        var animation = LoadAnimation(_selection.Path);
        if (animation is null)
        {
            StopAnimation();
            _runner.SetProfile(ScenePresets.Blank());
            ErrorText = L.T("Main.AnimationMissing");
            return;
        }
        PauseRunnerForAnimation();
        double fps = SceneCatalog.ClampAnimationFps(_selection.AnimationFps);
        _animPlayer.DeviceIntervalMs = AnimationPlayer.IntervalForFps(fps);
        int frame = _animPlayer.IsPlaying || _animPlayer.IsPaused ? _animPlayer.CurrentIndex : startFrame;
        bool keepPaused = _animPlayer.IsPaused || startPaused;
        _animPlayer.Play(animation, toDevice: true, startIndex: frame);
        if (keepPaused) _animPlayer.Pause();
        AnimationPlaying = !keepPaused;
    }

    private FrameAnimation? LoadAnimation(string? path)
    {
        if (path is null) return null;
        if (!_animations.TryGetValue(path, out var animation))
        {
            try { animation = FrameAnimationLoader.Load(File.ReadAllText(path)); }
            catch { return null; }
            _animations[path] = animation;
        }
        return _selection.AnimationMirror ? animation.MirroredHorizontally() : animation;
    }

    private void StopAnimation()
    {
        if (_animPlayer.IsPlaying || _animPlayer.IsPaused) _animPlayer.Stop();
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

    /// <summary>Copy the selected card's saved settings into the adjust-panel controls.</summary>
    private void LoadControlsFromSelection()
    {
        _loading = true;
        try
        {
            var s = _selection;
            ActiveColor = s.Kind switch
            {
                SceneKind.Clock => s.Clock.Color,
                SceneKind.Date => s.Date.Color,
                SceneKind.Text => s.Text.Color,
                SceneKind.Solid => s.Solid.Color,
                SceneKind.Metrics => s.Metrics.Color,
                _ => ActiveColor,
            };
            ActiveRainbow = s.Kind switch
            {
                SceneKind.Clock => s.Clock.Rainbow,
                SceneKind.Date => s.Date.Rainbow,
                SceneKind.Text => s.Text.Rainbow,
                _ => false,
            };
            Hour24 = s.Clock.Hour24;
            ShowSeconds = s.Clock.ShowSeconds;
            foreach (var o in DateOptions) o.IsSelected = o.Format == s.Date.Format;
            RefreshDateSamples();
            TextContent = s.Text.Content;
            Marquee = s.Text.Marquee;
            TextAlignment = s.Text.Alignment;
            MetricCpuLoad = s.Metrics.Metrics.Contains(MetricKind.CpuLoad);
            MetricCpuTemp = s.Metrics.Metrics.Contains(MetricKind.CpuTemp);
            MetricGpuTemp = s.Metrics.Metrics.Contains(MetricKind.GpuTemp);
            MetricMemory = s.Metrics.Metrics.Contains(MetricKind.MemoryUsed);
            AnimationFps = SceneCatalog.ClampAnimationFps(s.AnimationFps);
            AnimationMirror = s.AnimationMirror;
        }
        finally { _loading = false; }
        foreach (var sw in Swatches) sw.IsSelected = string.Equals(sw.Hex, ActiveColor, StringComparison.OrdinalIgnoreCase);
        UpdateTextHints();
    }

    // ---- thumbnails ---------------------------------------------------------------

    private void RenderThumbnail(SceneCardViewModel card)
    {
        if (card.IsAddCard) return;
        try
        {
            byte[] frame;
            if (card.Kind == SceneKind.Animation)
            {
                var animation = LoadAnimationRaw(card.Path);
                frame = animation?.DeviceFrames[0] ?? new byte[Matrix900.FrameSize];
            }
            else
            {
                var profile = SceneCatalog.Build(_selection with { Kind = card.Kind, Path = card.Path }, _settings.WeekdayLanguage)
                              ?? ScenePresets.Blank();
                frame = _thumbCompositor.Render(profile, DateTimeOffset.Now, 0, _metrics.Sample()).DeviceFramebuffer;
            }
            card.Thumbnail = FramePreview.ToBitmap(frame);
        }
        catch { /* a thumbnail must never break the screen */ }
    }

    private FrameAnimation? LoadAnimationRaw(string? path)
    {
        if (path is null) return null;
        if (_animations.TryGetValue(path, out var a)) return a;
        try { a = FrameAnimationLoader.Load(File.ReadAllText(path)); } catch { return null; }
        _animations[path] = a;
        return a;
    }

    private int _tickCount;

    private void OnTick()
    {
        UpdateConnection();
        if (++_tickCount % 30 == 0)
        {
            RefreshDateSamples();
            foreach (var c in Cards) if (c.Kind is SceneKind.Clock or SceneKind.Date or SceneKind.Metrics) RenderThumbnail(c);
        }
    }

    // ---- settings window --------------------------------------------------------------

    /// <summary>Raised when the person opens 設定 (the View shows the settings window).</summary>
    public event Action? SettingsRequested;

    /// <summary>Raised to open the AI 設計 window (the View opens it).</summary>
    public event Action? AiRequested;

    [RelayCommand]
    private void OpenAi() => AiRequested?.Invoke();

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke();

    public bool IsElevatedProcess => !ShowAdminHint;

    // ---- designer -------------------------------------------------------------------

    [RelayCommand]
    private void OpenDesigner() => DesignerRequested?.Invoke(false);

    /// <summary>
    /// A 設計工作室 wired to this panel: "放到燈條上試試" shows the design as a custom
    /// scene, "儲存到我的畫面" saves it into the library and selects its card.
    /// </summary>
    public StudioViewModel CreateStudio(bool fresh)
    {
        ProfileConfigV2? initial = null;
        string name = L.T("Library.DefaultName");
        string? path = null;
        if (!fresh)
        {
            if (_customProfile is not null)
            {
                initial = _customProfile;
            }
            else if (SelectedCard is { Kind: SceneKind.Design, IsLibraryItem: true, Path: { } p } card)
            {
                initial = SceneCatalog.Build(_selection with { Kind = SceneKind.Design, Path = p });
                name = card.Title;
                path = p;
            }
        }
        return new StudioViewModel(initial, name, path, _settings.WeekdayLanguage, ApplyDesign, SaveDesignToLibrary);
    }

    /// <summary>Save (or update) a design in 我的畫面, then show its card. Returns the saved file, or null.</summary>
    private string? SaveDesignToLibrary(string name, ProfileConfigV2 profile, string? replacing)
    {
        try
        {
            if (replacing is not null && File.Exists(replacing)
                && SceneLibrary.DisplayName(replacing) != name.Trim())
            {
                // Renamed in the studio: rename the file first, then overwrite it.
                replacing = _library.Rename(new SceneEntry(SceneKind.Design, "", "", replacing), name).Path;
            }
            var entry = _library.SaveDesign(name, profile, replacing);
            _customProfile = null;
            SelectedCard = null;
            RebuildCards();
            if (Cards.FirstOrDefault(c => c.Path == entry.Path) is { } card) SelectCard(card);
            Notice = L.F("Main.SavedToLibrary", entry.Title);
            return entry.Path;
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();
            return null;
        }
    }

    private void ApplyDesign(ProfileConfigV2 profile)
    {
        _customProfile = profile;
        foreach (var c in Cards) c.IsSelected = false;
        SelectedCard = null;
        SelectedKind = null;
        PreviewTitle = L.T("Scene.CustomDesign");
        ApplySelection();
    }

    // ---- background handoff ---------------------------------------------------------

    /// <summary>Capture what the panel is showing so the background runner can carry on from it.</summary>
    public SessionState CaptureSession()
    {
        string label = SelectedCard?.Title ?? SessionState.CustomDesignLabel;
        if (_customProfile is null && _selection.Kind == SceneKind.Animation && _selection.Path is not null)
        {
            return new SessionState
            {
                Mode = SessionMode.Animation,
                Label = label,
                Brightness = _lastAppliedBrightness,
                Profile = SceneCatalog.Clock(_selection.Clock),
                Animation = new AnimationSession
                {
                    Path = _selection.Path,
                    Fps = _selection.AnimationFps,
                    Mirror = _selection.AnimationMirror,
                    Paused = _animPlayer.IsPaused,
                    FrameIndex = _animPlayer.CurrentIndex,
                },
            };
        }
        return new SessionState
        {
            Mode = SessionMode.Profile,
            Label = label,
            Brightness = _lastAppliedBrightness,
            Profile = _customProfile ?? _runner.Profile ?? ScenePresets.Clock(),
        };
    }

    /// <summary>Continue from the background runner's session: the same animation frame, or its design.</summary>
    public void RestoreSession(SessionState session)
    {
        if (session.Mode == SessionMode.Animation && session.Animation is { } a
            && _selection.Kind == SceneKind.Animation
            && string.Equals(Path.GetFileName(a.Path), Path.GetFileName(_selection.Path), StringComparison.OrdinalIgnoreCase))
        {
            StopAnimation();
            ApplySelection(a.FrameIndex, a.Paused);
        }
        else if (session.Mode == SessionMode.Profile && session.Label == SessionState.CustomDesignLabel && session.Profile is not null)
        {
            ApplyDesign(session.Profile);
        }
    }

    // ---- settings ---------------------------------------------------------------

    public AppSettings Settings => _settings;

    /// <summary>Replace the settings (from the settings window) and re-apply what they affect.</summary>
    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings with { Scene = _selection, Brightness = _settings.Brightness, AllowAiControl = _settings.AllowAiControl };
        RefreshDateSamples();
        ApplySelection();
        SaveSettings();
    }

    private void ScheduleSave()
    {
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    public void SaveSettings()
    {
        _settings = _settings with { Scene = _selection };
        if (_sandbox) return;
        try { AppSettingsStore.Save(_settings); } catch { /* not fatal */ }
    }

    // ---- device events ------------------------------------------------------------

    private void OnFrameRendered(byte[] deviceFrame)
        => Dispatcher.UIThread.Post(() =>
        {
            _renderCount++;
            RenderInfo = $"scene={_selection.Kind} custom={_customProfile is not null} frames={_renderCount} lit={Lit(deviceFrame)}";
            UpdatePreview(deviceFrame);
        });

    private void OnAnimationFrame(byte[] deviceFrame)
        => Dispatcher.UIThread.Post(() =>
        {
            RenderInfo = $"animation frame={_animPlayer.CurrentIndex} playing={_animPlayer.IsPlaying} interval={_animPlayer.DeviceIntervalMs}ms";
            UpdatePreview(deviceFrame);
        });

    private void OnStatusChanged(DeviceWorkerSnapshot s)
        => Dispatcher.UIThread.Post(() =>
        {
            bool was = _deviceAvailable;
            _deviceAvailable = s.DeviceAvailable;
            if (!s.DeviceAvailable && was) _unavailableSince = DateTime.UtcNow;
            if (s.DeviceAvailable) _unavailableSince = null;
            UpdateConnection();
            DevicePath = s.DevicePath;
            if (!string.IsNullOrEmpty(s.LastDisplayError)) LastError = s.LastDisplayError;
            DetailStats =
                $"Uploads {s.SuccessfulUploads}   Dupes skipped {s.DuplicateFramesSkipped}   " +
                $"Failed {s.FrameTransactionsFailed}   Pending {s.PendingCommands}" +
                (s.MultipleDeviceWarning is { } w ? $"\n{w}" : "");
        });

    private static int Lit(byte[] f)
    {
        int lit = 0;
        for (int i = 0; i < f.Length; i += 3) if (f[i] != 0 || f[i + 1] != 0 || f[i + 2] != 0) lit++;
        return lit;
    }

    private void UpdatePreview(byte[] deviceFrame)
    {
        PreviewLeft = FramePreview.ToBitmap(deviceFrame, 0, Matrix900.FirstSegmentColumns);
        PreviewRight = FramePreview.ToBitmap(deviceFrame, Matrix900.FirstSegmentColumns,
            Matrix900.MatrixWidth - Matrix900.FirstSegmentColumns);
    }

    // ---- helpers ------------------------------------------------------------------

    private static DispatcherTimer Debounce(int ms, Action action)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); action(); };
        return t;
    }

    private bool TrySend(Action action)
    {
        try { action(); return true; }
        catch (Exception ex) { LastError = ex.Message; return false; }
    }

    private static bool IsElevated()
    {
        try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        catch { return false; }
    }

    public void Shutdown()
    {
        StopControl();
        _tick.Stop();
        _applyDebounce.Stop();
        _saveDebounce.Stop();
        if (_brightnessDebounce.IsEnabled) { _brightnessDebounce.Stop(); SendBrightness(); }
        SaveSettings();
        try { _animPlayer.Dispose(); } catch { }
        try { _runner.Dispose(); } catch { }
        try { _worker.StatusChanged -= OnStatusChanged; _worker.Stop(); } catch { }
    }
}
