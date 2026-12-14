using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using NexWinLinq.App.ViewModels;

namespace NexWinLinq.App.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow() => AvaloniaXamlLoader.Load(this);

    public SettingsWindow(SettingsViewModel vm) : this() => DataContext = vm;
}
