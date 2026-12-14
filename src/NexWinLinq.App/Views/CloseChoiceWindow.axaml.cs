using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NexWinLinq.App.Views;

public enum CloseChoice { Cancel, FullyClose, Background }

/// <summary>What the person chose when closing, and whether to stop asking.</summary>
public sealed record CloseDecision(CloseChoice Choice, bool Remember);

public partial class CloseChoiceWindow : Window
{
    public CloseChoiceWindow() => AvaloniaXamlLoader.Load(this);

    private bool Remember => this.FindControl<CheckBox>("RememberBox")?.IsChecked == true;

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(new CloseDecision(CloseChoice.Cancel, false));
    private void OnFullyClose(object? sender, RoutedEventArgs e) => Close(new CloseDecision(CloseChoice.FullyClose, Remember));
    private void OnBackground(object? sender, RoutedEventArgs e) => Close(new CloseDecision(CloseChoice.Background, Remember));

    /// <summary>Show the dialog modally; closing it any other way counts as Cancel.</summary>
    public static async Task<CloseDecision> ShowAsync(Window owner)
        => await new CloseChoiceWindow().ShowDialog<CloseDecision?>(owner) ?? new CloseDecision(CloseChoice.Cancel, false);
}
