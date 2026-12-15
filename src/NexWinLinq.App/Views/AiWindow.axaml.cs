using Avalonia.Controls;
using NexWinLinq.App.ViewModels;

namespace NexWinLinq.App.Views;

public partial class AiWindow : Window
{
    public AiWindow() => InitializeComponent();

    public AiWindow(AiViewModel vm) : this()
    {
        DataContext = vm;
        vm.CopyText = async text =>
        {
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
        };
        Closed += (_, _) => vm.Dispose();
    }
}
