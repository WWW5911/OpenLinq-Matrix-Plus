using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NexWinLinq.App.Views;

public enum CloseChoice { Cancel, FullyClose, Background }

public partial class CloseChoiceWindow : Window
{
    public CloseChoiceWindow() => AvaloniaXamlLoader.Load(this);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(CloseChoice.Cancel);
    private void OnFullyClose(object? sender, RoutedEventArgs e) => Close(CloseChoice.FullyClose);
    private void OnBackground(object? sender, RoutedEventArgs e) => Close(CloseChoice.Background);

    /// <summary>Show the dialog modally and return the user's choice (Cancel if dismissed).</summary>
    public static async Task<CloseChoice> ShowAsync(Window owner)
        => await new CloseChoiceWindow().ShowDialog<CloseChoice>(owner);
}
