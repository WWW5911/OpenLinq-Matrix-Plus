using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

/// <summary>One choice of the animation speed limit.</summary>
public sealed record FpsOption(double Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The settings window. Every change takes effect immediately (like the main
/// screen), by handing a new <see cref="AppSettings"/> to the owner.
/// </summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly Action<AppSettings> _onChanged;
    private readonly Action _restartAsAdmin;
    private AppSettings _settings;
    private readonly bool _loading;

    private readonly Action? _openLibraryFolder;

    public SettingsViewModel(AppSettings settings, Action<AppSettings> onChanged, Action restartAsAdmin, bool isElevated,
        Action? openLibraryFolder = null)
    {
        _settings = settings;
        _onChanged = onChanged;
        _restartAsAdmin = restartAsAdmin;
        _openLibraryFolder = openLibraryFolder;
        IsElevated = isElevated;

        _loading = true;
        StartWithWindows = settings.StartWithWindows;
        CloseAsk = settings.CloseAction == CloseAction.Ask;
        CloseBackground = settings.CloseAction == CloseAction.Background;
        CloseExit = settings.CloseAction == CloseAction.Exit;
        WeekdayEnglish = settings.WeekdayLanguage == WeekdayLanguage.English;
        WeekdayGerman = settings.WeekdayLanguage == WeekdayLanguage.German;
        SelectedFps = FpsOptions.OrderBy(o => Math.Abs(o.Value - settings.MaxAnimationFps)).First();
        _loading = false;
    }

    // ---- 一般 ----------------------------------------------------------------

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _closeAsk;
    [ObservableProperty] private bool _closeBackground;
    [ObservableProperty] private bool _closeExit;

    partial void OnStartWithWindowsChanged(bool value) => Push();
    partial void OnCloseAskChanged(bool value) { if (value) Push(); }
    partial void OnCloseBackgroundChanged(bool value) { if (value) Push(); }
    partial void OnCloseExitChanged(bool value) { if (value) Push(); }

    // ---- 燈條 ----------------------------------------------------------------

    [ObservableProperty] private bool _weekdayEnglish;
    [ObservableProperty] private bool _weekdayGerman;

    partial void OnWeekdayEnglishChanged(bool value) { if (value) Push(); }
    partial void OnWeekdayGermanChanged(bool value) { if (value) Push(); }

    public IReadOnlyList<FpsOption> FpsOptions { get; } = new[]
    {
        new FpsOption(2.0, "每秒 2 張（建議）"),
        new FpsOption(3.0, "每秒 3 張"),
        new FpsOption(5.0, "每秒 5 張（燈條可能卡住）"),
    };

    [ObservableProperty] private FpsOption? _selectedFps;

    partial void OnSelectedFpsChanged(FpsOption? value) => Push();

    // ---- 系統監控 --------------------------------------------------------------

    public bool IsElevated { get; }
    public bool CanElevate => !IsElevated;

    public string AdminStatus => IsElevated
        ? "目前已用系統管理員身分執行，可以讀取溫度和風扇。"
        : "目前沒有系統管理員權限：CPU 使用率和記憶體可以顯示，溫度和風扇會顯示「--」。";

    [RelayCommand]
    private void RestartAsAdmin() => _restartAsAdmin();

    // ---- 我的畫面 ----------------------------------------------------------------

    public bool CanOpenLibrary => _openLibraryFolder is not null;

    [RelayCommand]
    private void OpenLibraryFolder() => _openLibraryFolder?.Invoke();

    // ---- 關於 ----------------------------------------------------------------

    public string Version { get; } =
        $"NexWinLinq {Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?"}";

    // ---- push -----------------------------------------------------------------

    private void Push()
    {
        if (_loading) return;
        _settings = _settings with
        {
            StartWithWindows = StartWithWindows,
            CloseAction = CloseBackground ? CloseAction.Background : CloseExit ? CloseAction.Exit : CloseAction.Ask,
            WeekdayLanguage = WeekdayGerman ? WeekdayLanguage.German : WeekdayLanguage.English,
            MaxAnimationFps = SelectedFps?.Value ?? _settings.MaxAnimationFps,
        };
        _onChanged(_settings);
    }
}
