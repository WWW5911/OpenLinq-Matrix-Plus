using Avalonia.Controls;
using NexWinLinq.App.ViewModels;
using NexWinLinq.Background;

namespace NexWinLinq.App.Views;

public partial class MainWindow : Window
{
    private EditorWindow? _designer;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not MainViewModel vm) return;
            vm.DesignerRequested += () => OpenDesigner(vm);
            vm.SettingsRequested += () => OpenSettings(vm);
        };
    }

    /// <summary>One designer window at a time; a second request brings it to the front.</summary>
    private void OpenDesigner(MainViewModel vm)
    {
        if (_designer is { IsVisible: true })
        {
            _designer.Activate();
            return;
        }
        _designer = new EditorWindow(vm.CreateDesigner());
        _designer.Closed += (_, _) => _designer = null;
        _designer.Show(this);
    }

    private void OpenSettings(MainViewModel vm)
    {
        var settings = new SettingsViewModel(
            vm.Settings,
            onChanged: s =>
            {
                vm.UpdateSettings(s);
                StartupRegistration.Apply(s.StartWithWindows);
            },
            restartAsAdmin: () => vm.RestartAsAdminCommand.Execute(null),
            isElevated: vm.IsElevatedProcess);
        _ = new SettingsWindow(settings).ShowDialog(this);
    }
}
