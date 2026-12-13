using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using NexWinLinq.App.ViewModels;

namespace NexWinLinq.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => WireDialogs();
    }

    private static readonly FilePickerFileType ProfileFileType = new("NexWinLinq profile")
    {
        Patterns = new[] { "*.json", "*.nexprofile.json" },
    };

    private void WireDialogs()
    {
        if (DataContext is not MainViewModel vm) return;
        vm.RequestOpenPath = OpenProfileAsync;
        vm.RequestSavePath = SaveProfileAsync;
        vm.Editor.RequestOpenPath = OpenProfileAsync;
        vm.Editor.RequestSavePath = SaveProfileAsync;
    }

    private async Task<string?> OpenProfileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import profile",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { ProfileFileType, FilePickerFileTypes.All },
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> SaveProfileAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export profile",
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { ProfileFileType },
        });
        return file?.TryGetLocalPath();
    }
}
