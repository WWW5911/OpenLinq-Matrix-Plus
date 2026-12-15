using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using NexWinLinq.App.Localization;
using NexWinLinq.App.ViewModels;
using NexWinLinq.App.Views;
using NexWinLinq.Background;
using NexWinLinq.Core.Metrics;

// OpenLinq Matrix Plus is a Windows application (Win32 tray, Windows sensors).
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
        if (args.Contains(NexWinLinq.Mcp.McpHost.Argument)) return RunMcp(args);
        if (args.Contains("--selftest")) { LanguageSetup.Choose(args, fromSettings: false); return SelfTest(); }
        if (args.Contains("--export-icon")) return ExportIcon(args);
        if (args.Contains("--screenshot")) return Screenshot(args);
        if (args.Contains("--readme-images")) return ReadmeImages.Run(args);
        return RunGui(args);
    }

    /// <summary>
    /// Development aid: render the real main window off-screen (headless Skia) once
    /// per card and save each as a PNG, so the layout can be checked without a
    /// window on anyone's screen. <c>--screenshot &lt;folder&gt;</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Screenshot(string[] args)
    {
        int i = Array.IndexOf(args, "--screenshot");
        string folder = i + 1 < args.Length ? args[i + 1] : "screenshots";
        System.IO.Directory.CreateDirectory(folder);
        LanguageSetup.Choose(args, fromSettings: false);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .WithLanguageFonts()
            .SetupWithoutStarting();

        var vm = new MainViewModel(NullSystemMetricsProvider.Instance, sandbox: true);
        try
        {
            var window = new MainWindow { DataContext = vm };
            window.Show();
            int n = 0;
            foreach (var card in vm.Cards.Where(c => c.IsSceneCard).ToList())
            {
                vm.SelectCardCommand.Execute(card);
                for (int k = 0; k < 6; k++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); }
                string file = System.IO.Path.Combine(folder, $"{++n:D2}-{card.Kind}.png");
                window.CaptureRenderedFrame()?.Save(file);
                Console.Error.WriteLine($"[screenshot] {file}");
                Console.Error.WriteLine($"    render: {vm.RenderInfo}");
                if (vm.LastError is { } err) Console.Error.WriteLine($"    error:  {err.Split('\n')[0]}");
            }

            void Capture(string name)
            {
                for (int k = 0; k < 8; k++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); }
                string file = System.IO.Path.Combine(folder, $"{++n:D2}-{name}.png");
                window.CaptureRenderedFrame()?.Save(file);
                Console.Error.WriteLine($"[screenshot] {file}");
            }

            // The text card's beginner hints: Chinese, lower case, and too long for the strip.
            vm.SelectCardCommand.Execute(vm.Cards.First(c => c.Kind == Core.Runtime.SceneKind.Text));
            vm.TextContent = "hello 你好 this sentence is too long";
            Capture("Text-hints");
            Console.Error.WriteLine($"    unsupported: {vm.TextUnsupportedHint}");
            Console.Error.WriteLine($"    lowercase hint: {vm.TextLowercaseHint}   too long: {vm.TextTooLong}");

            // No device in the sandbox: after a few seconds the not-found guidance appears.
            System.Threading.Thread.Sleep(4500);
            Capture("NotFound");

            // 我的畫面: import a design (the sandbox library is an empty temp folder), then ask to delete it.
            string design = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CPU 與 GPU.json");
            System.IO.File.WriteAllText(design, Core.Rendering.Scene.ProfileSerializer.Serialize(
                Core.Runtime.SceneCatalog.Metrics(new Core.Runtime.MetricsChoice())));
            vm.RequestOpenPath = () => System.Threading.Tasks.Task.FromResult<string?>(design);
            vm.ImportCommand.Execute(null);
            Capture("Library-imported");
            vm.DeleteCommand.Execute(null);
            Capture("Library-confirm-delete");
            Console.Error.WriteLine($"    cards: {string.Join(", ", vm.Cards.Select(c => c.Title))}");

            // The other windows a beginner meets.
            void CaptureWindow(Avalonia.Controls.Window w, string name)
            {
                w.Show();
                for (int k = 0; k < 8; k++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); }
                string file = System.IO.Path.Combine(folder, $"{++n:D2}-{name}.png");
                w.CaptureRenderedFrame()?.Save(file);
                Console.Error.WriteLine($"[screenshot] {file}");
                w.Close();
            }
            // 設計工作室: fresh design, add a block onto a full strip, drag, squeeze a clock, undo.
            var sv = vm.CreateStudio(fresh: true);
            var studio = new StudioWindow(sv) { Width = 1100, Height = 880 };
            studio.Show();
            void Shot(string name)
            {
                for (int k = 0; k < 8; k++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); }
                string file = System.IO.Path.Combine(folder, $"{++n:D2}-{name}.png");
                studio.CaptureRenderedFrame()?.Save(file);
                Console.Error.WriteLine($"[screenshot] {file}");
                Console.Error.WriteLine("    blocks: " + string.Join("  ", sv.Blocks.Select(b =>
                    $"{b.KindName}[{b.DeviceX}..{b.DeviceX + b.Width - 1}]{(b.HasProblem ? "!" : "")}")));
                if (sv.Message is { } m) Console.Error.WriteLine($"    message: {m}");
                if (sv.Error is { } er) Console.Error.WriteLine($"    error: {er}");
            }
            Shot("Studio-template");
            sv.AddBlockCommand.Execute(sv.Palette.First(p => p.Kind == BlockKind.Text));
            Shot("Studio-add-makes-room");
            var date = sv.Blocks.First(b => b.Kind == BlockKind.Date);
            sv.BeginDrag(date, DragMode.ResizeLeft, date.DeviceX);
            sv.DragTo(date.DeviceX + 10);                      // shrink the date from the left
            sv.EndDrag();
            var clock = sv.Blocks.First(b => b.Kind == BlockKind.Clock);
            sv.SelectBlockCommand.Execute(clock);
            sv.PreciseWidth = 8;                               // far too narrow for 12:00
            sv.TryOnPanelCommand.Execute(null);                // must refuse, pointing at the red block
            Shot("Studio-too-narrow");
            sv.UndoCommand.Execute(null);
            Shot("Studio-undo");
            sv.DesignName = "我的第一個設計";
            sv.SaveCommand.Execute(null);
            Console.Error.WriteLine($"    after save: unsaved={sv.HasUnsavedChanges} selected='{vm.SelectedCard?.Title}' " +
                                    $"cards: {string.Join(", ", vm.Cards.Select(c => c.Title))}");
            studio.Close();

            CaptureWindow(new SettingsWindow(new SettingsViewModel(vm.Settings, _ => { }, () => { }, vm.IsElevatedProcess)), "Settings");
            CaptureWindow(new CloseChoiceWindow(), "CloseDialog");
            CaptureWindow(new AiWindow(new AiViewModel(vm, exe: @"C:\Apps\OpenLinqMatrixPlus\OpenLinqMatrixPlus.exe")), "AiWindow");
            window.Close();
        }
        finally { vm.Shutdown(); }
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunBackground() => BackgroundHost.Run();

    /// <summary>
    /// The MCP server for AI assistants, on stdio (the assistant starts this exe with --mcp).
    /// It designs and previews by itself and asks the running app to show things, starting the
    /// tray runner when nothing is running. No Avalonia is loaded.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunMcp(string[] args)
        => NexWinLinq.Mcp.McpHost.RunAsync(args,
            startApp: () => SelfLauncher.TryStart(BackgroundHost.Argument),
            createMetrics: () => new NexWinLinq.Platform.Windows.WindowsSystemMetricsProvider()).GetAwaiter().GetResult();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunGui(string[] args)
    {
        // If the lightweight runner is in the tray, take the panel back from it
        // first (it saves its session and releases the device), then carry on
        // from that session instead of starting from the default scene.
        bool tookOver = InstanceCoordinator.TakeOverFromRunner(TimeSpan.FromSeconds(8));
        App.RestoreSessionOnStart = tookOver || args.Contains(BackgroundHost.RestoreArgument);
        LanguageSetup.Choose(args, fromSettings: true);

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .WithLanguageFonts()
            .LogToTrace();

    /// <summary>Write the blossom .ico used as the executable icon: <c>--export-icon &lt;path&gt;</c>.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ExportIcon(string[] args)
    {
        int i = Array.IndexOf(args, "--export-icon");
        string path = i + 1 < args.Length ? args[i + 1] : "openlinq.ico";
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
                .WithLanguageFonts()
                .SetupWithoutStarting();

            MainViewModel? vm = null;
            try
            {
                vm = new MainViewModel(NullSystemMetricsProvider.Instance, sandbox: true);
                var window = new MainWindow { DataContext = vm };
                window.Show();
                Dispatcher.UIThread.RunJobs();          // force layout + templating of both tabs
                window.Close();
                Dispatcher.UIThread.RunJobs();
                // Open the studio too, so its window is exercised as well.
                var studio = new StudioWindow(vm.CreateStudio(fresh: true));
                studio.Show();
                Dispatcher.UIThread.RunJobs();
                studio.Close();
                Console.Error.WriteLine("[selftest] view tree built OK; "
                    + $"{vm.Cards.Count} cards, selected '{vm.SelectedCard?.Title}', studio opened.");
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
