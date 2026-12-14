using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using NexWinLinq.App.ViewModels;

namespace NexWinLinq.App.Views;

public partial class EditorWindow : Window
{
    private static readonly FilePickerFileType DesignFile = new("NexWinLinq 設計") { Patterns = new[] { "*.json" } };

    public EditorWindow() => AvaloniaXamlLoader.Load(this);

    public EditorWindow(EditorViewModel vm) : this()
    {
        DataContext = vm;
        vm.RequestOpenPath = OpenAsync;
        vm.RequestSavePath = SaveAsync;
    }

    private async Task<string?> OpenAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "開啟設計",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType> { DesignFile },
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    private async Task<string?> SaveAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "儲存設計",
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = new List<FilePickerFileType> { DesignFile },
        });
        return file?.TryGetLocalPath();
    }
}
