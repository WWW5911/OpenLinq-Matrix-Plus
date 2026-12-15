using NexWinLinq.Core.Localization;
using NexWinLinq.Core;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using NexWinLinq.App.ViewModels;
using NexWinLinq.Background;

namespace NexWinLinq.App.Views;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType NexWinLinqFile = new(L.F("File.Type", AppInfo.Name)) { Patterns = new[] { "*.json" } };

    private StudioWindow? _studio;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainViewModel vm) return;
            vm.DesignerRequested += fresh => OpenStudio(vm, fresh);
            vm.SettingsRequested += () => OpenSettings(vm);
            vm.AiRequested += () => OpenAi(vm);
            vm.RequestOpenPath = OpenFileAsync;
            vm.RequestSavePath = SaveFileAsync;
        };
    }

    /// <summary>One studio window at a time; a second request brings it to the front.</summary>
    private void OpenStudio(MainViewModel vm, bool fresh)
    {
        if (_studio is { IsVisible: true })
        {
            _studio.Activate();
            return;
        }
        _studio = new StudioWindow(vm.CreateStudio(fresh));
        _studio.Closed += (_, _) => _studio = null;
        _studio.Show(this);
    }

    private AiWindow? _ai;

    /// <summary>The AI 設計 window: one at a time, beside the main window (not modal, so the strip can be watched).</summary>
    private void OpenAi(MainViewModel vm)
    {
        if (_ai is not null) { _ai.Activate(); return; }
        _ai = new AiWindow(new AiViewModel(vm));
        _ai.Closed += (_, _) => _ai = null;
        _ai.Show(this);
    }

    private void OpenSettings(MainViewModel vm)
    {
        var settings = new SettingsViewModel(
            vm.Settings,
            onChanged: vm.UpdateSettings,
            restartAsAdmin: () => vm.RestartAsAdminCommand.Execute(null),
            restartForLanguage: vm.RequestRestart,
            startupDisabledByWindows: !vm.IsSandboxed && StartupRegistration.IsDisabledByWindows(),
            setStartup: on => { if (!vm.IsSandboxed) StartupRegistration.SetByUser(on); },
            isElevated: vm.IsElevatedProcess,
            openLibraryFolder: () =>
            {
                Directory.CreateDirectory(vm.LibraryFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{vm.LibraryFolder}\"") { UseShellExecute = true });
            });
        _ = new SettingsWindow(settings).ShowDialog(this);
    }

    private async Task<string?> OpenFileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L.T("File.ImportTitle"),
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { NexWinLinqFile, FilePickerFileTypes.All },
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> SaveFileAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = L.T("File.SaveTitle"),
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { NexWinLinqFile },
        });
        return file?.TryGetLocalPath();
    }
}
