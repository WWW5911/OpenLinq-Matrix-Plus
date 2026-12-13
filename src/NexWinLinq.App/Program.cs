using System;
using System.Linq;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using NexWinLinq.App.ViewModels;
using NexWinLinq.App.Views;
using NexWinLinq.Core.Metrics;

namespace NexWinLinq.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--selftest"))
            return SelfTest();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    /// <summary>
    /// Build the whole view tree headlessly (no window on screen) to confirm the
    /// XAML loads, both tabs template, and the editor seeds without throwing.
    /// Returns 0 on success, 1 on failure. Used in CI and during development.
    /// </summary>
    private static int SelfTest()
    {
        int code = 0;
        try
        {
            AppBuilder.Configure<App>()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true })
                .WithInterFont()
                .SetupWithoutStarting();

            MainViewModel? vm = null;
            try
            {
                vm = new MainViewModel(NullSystemMetricsProvider.Instance);
                var window = new MainWindow { DataContext = vm };
                window.Show();
                Dispatcher.UIThread.RunJobs();          // force layout + templating of both tabs
                window.Close();
                Dispatcher.UIThread.RunJobs();
                Console.Error.WriteLine("[selftest] view tree built OK; "
                    + $"editor seeded with {vm.Editor.Regions.Count} region(s).");
            }
            finally
            {
                vm?.Shutdown();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[selftest] FAILED: {ex}");
            code = 1;
        }
        return code;
    }
}
