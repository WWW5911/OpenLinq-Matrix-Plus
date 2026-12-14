using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using NexWinLinq.App.ViewModels;

namespace NexWinLinq.App.Views;

public partial class StudioWindow : Window
{
    private bool _dragging;
    private bool _closeConfirmed;

    public StudioWindow() => AvaloniaXamlLoader.Load(this);

    public StudioWindow(StudioViewModel vm) : this()
    {
        DataContext = vm;
        vm.CloseRequested += () =>
        {
            _closeConfirmed = true;
            Close();
        };
        Closing += (_, e) =>
        {
            if (_closeConfirmed || !vm.HasUnsavedChanges) return;
            e.Cancel = true;                       // ask first: save, discard or keep editing
            vm.ConfirmingClose = true;
        };
    }

    private StudioViewModel? Vm => DataContext as StudioViewModel;
    private Control Strip => this.FindControl<Panel>("StripCanvas")!;

    private void OnBack(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Start moving or resizing the block under the pointer ("move", "left" or "right" handle).</summary>
    private void OnBlockPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is not { } vm || !e.GetCurrentPoint(Strip).Properties.IsLeftButtonPressed) return;
        if (FindHandle(e.Source as Visual) is not { } hit) return;

        var mode = hit.Tag switch
        {
            "left" => DragMode.ResizeLeft,
            "right" => DragMode.ResizeRight,
            _ => DragMode.Move,
        };
        vm.BeginDrag(hit.Block, mode, StudioBlockViewModel.ColumnAt(e.GetPosition(Strip).X));
        e.Pointer.Capture(sender as IInputElement);
        _dragging = true;
        e.Handled = true;
    }

    private void OnBlockMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || Vm is not { } vm) return;
        vm.DragTo(StudioBlockViewModel.ColumnAt(e.GetPosition(Strip).X));
    }

    private void OnBlockReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        Vm?.EndDrag();
    }

    /// <summary>The nearest tagged handle (and its block) at or above a visual.</summary>
    private static (string Tag, StudioBlockViewModel Block)? FindHandle(Visual? visual)
    {
        for (var v = visual; v is not null; v = v.GetVisualParent())
        {
            if (v is Control { Tag: string tag, DataContext: StudioBlockViewModel block } && tag is "move" or "left" or "right")
                return (tag, block);
        }
        return null;
    }
}
