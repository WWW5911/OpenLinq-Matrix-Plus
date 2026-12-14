using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using NexWinLinq.App.ViewModels;
using NexWinLinq.App.Views;
using NexWinLinq.Background;
using NexWinLinq.Core.Metrics;

// NexWinLinq is a Windows application (Win32 tray, Windows sensors).
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace NexWinLinq.App;

internal static class Program
{
    /// <summary>
    /// One executable, several modes. Each mode lives in its own non-inlined method,
    /// so the JIT only compiles — and the runtime only loads the assemblies of — the
    /// mode actually chosen. In particular <c>--background</c> never touches Avalonia,
    /// which is what keeps the tray runner's footprint small.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains(BackgroundHost.Argument)) return RunBackground();
        if (args.Contains("--selftest")) return SelfTest();
        if (args.Contains("--export-icon")) return ExportIcon(args);
        return RunGui(args);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunBackground() => BackgroundHost.Run();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunGui(string[] args)
    {
        // If the lightweight runner is in the tray, take the panel back from it
        // first (it saves its session and releases the device), then carry on
        // from that session instead of starting from the default scene.
        bool tookOver = InstanceCoordinator.TakeOverFromRunner(TimeSpan.FromSeconds(8));
        App.RestoreSessionOnStart = tookOver || args.Contains(BackgroundHost.RestoreArgument);

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    /// <summary>Write the blossom .ico used as the executable icon: <c>--export-icon &lt;path&gt;</c>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ExportIcon(string[] args)
    {
        int i = Array.IndexOf(args, "--export-icon");
        string path = i + 1 < args.Length ? args[i + 1] : "nexwinlinq.ico";
        BlossomIconFactory.WriteIcoFile(path);
        Console.Error.WriteLine($"[export-icon] wrote {path}");
        return 0;
    }

    /// <summary>
    /// Build the whole view tree headlessly (no window on screen) to confirm the
    /// XAML loads, both tabs template, and the editor seeds without throwing.
    /// Returns 0 on success, 1 on failure. Used in CI and during development.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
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
