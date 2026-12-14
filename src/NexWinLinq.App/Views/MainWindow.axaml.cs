using Avalonia.Controls;
using NexWinLinq.App.ViewModels;

namespace NexWinLinq.App.Views;

public partial class MainWindow : Window
{
    private EditorWindow? _designer;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel vm) vm.DesignerRequested += () => OpenDesigner(vm);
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
}
