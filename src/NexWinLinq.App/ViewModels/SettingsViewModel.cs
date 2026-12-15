using NexWinLinq.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App.ViewModels;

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
    private readonly Action? _restartForLanguage;

    private readonly Action<bool>? _setStartup;

    /// <param name="startupDisabledByWindows">Task Manager has turned the start-up entry off: the switch shows off.</param>
    /// <param name="setStartup">Called when the user flips the start-up switch (before the settings are pushed).</param>
    public SettingsViewModel(AppSettings settings, Action<AppSettings> onChanged, Action restartAsAdmin, bool isElevated,
        Action? openLibraryFolder = null, Action? restartForLanguage = null,
        bool startupDisabledByWindows = false, Action<bool>? setStartup = null)
    {
        _restartForLanguage = restartForLanguage;
        _setStartup = setStartup;
        StartupDisabledByWindows = settings.StartWithWindows && startupDisabledByWindows;
        _settings = settings;
        _onChanged = onChanged;
        _restartAsAdmin = restartAsAdmin;
        _openLibraryFolder = openLibraryFolder;
        IsElevated = isElevated;

        _loading = true;
        LanguageAuto = settings.Language == AppLanguage.Auto;
        LanguageTraditional = settings.Language == AppLanguage.TraditionalChinese;
        LanguageSimplified = settings.Language == AppLanguage.SimplifiedChinese;
        LanguageEnglish = settings.Language == AppLanguage.English;
        StartWithWindows = settings.StartWithWindows && !StartupDisabledByWindows;
        CloseAsk = settings.CloseAction == CloseAction.Ask;
        CloseBackground = settings.CloseAction == CloseAction.Background;
        CloseExit = settings.CloseAction == CloseAction.Exit;
        WeekdayEnglish = settings.WeekdayLanguage == WeekdayLanguage.English;
        WeekdayGerman = settings.WeekdayLanguage == WeekdayLanguage.German;
        _loading = false;
    }

    // ---- 語言 ----------------------------------------------------------------

    [ObservableProperty] private bool _languageAuto;
    [ObservableProperty] private bool _languageTraditional;
    [ObservableProperty] private bool _languageSimplified;
    [ObservableProperty] private bool _languageEnglish;

    partial void OnLanguageAutoChanged(bool value) { if (value) LanguagePicked(); }
    partial void OnLanguageTraditionalChanged(bool value) { if (value) LanguagePicked(); }
    partial void OnLanguageSimplifiedChanged(bool value) { if (value) LanguagePicked(); }
    partial void OnLanguageEnglishChanged(bool value) { if (value) LanguagePicked(); }

    private AppLanguage ChosenLanguage =>
        LanguageTraditional ? AppLanguage.TraditionalChinese :
        LanguageSimplified ? AppLanguage.SimplifiedChinese :
        LanguageEnglish ? AppLanguage.English : AppLanguage.Auto;

    /// <summary>The chosen language differs from the one on screen: offer to reopen.</summary>
    public bool LanguageNeedsRestart => L.Resolve(ChosenLanguage) != L.Current;

    public bool CanRestartForLanguage => _restartForLanguage is not null;

    private void LanguagePicked()
    {
        OnPropertyChanged(nameof(LanguageNeedsRestart));
        Push();
    }

    [RelayCommand]
    private void RestartForLanguage() => _restartForLanguage?.Invoke();

    // ---- 一般 ----------------------------------------------------------------

    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _closeAsk;
    [ObservableProperty] private bool _closeBackground;
    [ObservableProperty] private bool _closeExit;

    /// <summary>Shown under the switch: Windows (Task Manager) is keeping it off.</summary>
    [ObservableProperty] private bool _startupDisabledByWindows;

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_loading) return;
        _setStartup?.Invoke(value);
        StartupDisabledByWindows = false;
        Push();
    }
    partial void OnCloseAskChanged(bool value) { if (value) Push(); }
    partial void OnCloseBackgroundChanged(bool value) { if (value) Push(); }
    partial void OnCloseExitChanged(bool value) { if (value) Push(); }

    // ---- 燈條 ----------------------------------------------------------------

    [ObservableProperty] private bool _weekdayEnglish;
    [ObservableProperty] private bool _weekdayGerman;

    partial void OnWeekdayEnglishChanged(bool value) { if (value) Push(); }
    partial void OnWeekdayGermanChanged(bool value) { if (value) Push(); }

    // ---- 系統監控 --------------------------------------------------------------

    public bool IsElevated { get; }
    public bool CanElevate => !IsElevated;

    public string AdminStatus => IsElevated
        ? L.T("Settings.AdminYes")
        : L.T("Settings.AdminNo");

    [RelayCommand]
    private void RestartAsAdmin() => _restartAsAdmin();

    // ---- 我的畫面 ----------------------------------------------------------------

    public bool CanOpenLibrary => _openLibraryFolder is not null;

    [RelayCommand]
    private void OpenLibraryFolder() => _openLibraryFolder?.Invoke();

    // ---- 關於 ----------------------------------------------------------------

    public string Version { get; } =
        $"{AppInfo.Name} {Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "?"}";

    // ---- push -----------------------------------------------------------------

    private void Push()
    {
        if (_loading) return;
        _settings = _settings with
        {
            Language = ChosenLanguage,
            StartWithWindows = StartWithWindows,
            CloseAction = CloseBackground ? CloseAction.Background : CloseExit ? CloseAction.Exit : CloseAction.Ask,
            WeekdayLanguage = WeekdayGerman ? WeekdayLanguage.German : WeekdayLanguage.English,
        };
        _onChanged(_settings);
    }
}
