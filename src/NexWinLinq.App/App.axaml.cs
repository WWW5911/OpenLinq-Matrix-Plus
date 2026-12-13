using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using NexWinLinq.Core.Metrics;
using NexWinLinq.App.ViewModels;
using NexWinLinq.App.Views;
using NexWinLinq.Platform.Windows;

namespace NexWinLinq.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ISystemMetricsProvider metrics;
            try { metrics = new WindowsSystemMetricsProvider(); }
            catch { metrics = NullSystemMetricsProvider.Instance; }

            var vm = new MainViewModel(metrics);
            desktop.MainWindow = new MainWindow { DataContext = vm };
            desktop.ShutdownRequested += (_, _) =>
            {
                vm.Shutdown();
                (metrics as System.IDisposable)?.Dispose();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
