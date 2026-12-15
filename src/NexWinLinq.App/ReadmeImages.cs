using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using NexWinLinq.App.Localization;
using NexWinLinq.App.ViewModels;
using NexWinLinq.App.Views;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;
using NexWinLinq.Core.Localization;
using NexWinLinq.Core.Runtime;

namespace NexWinLinq.App;

/// <summary>
/// Development aid: <c>--readme-images &lt;folder&gt;</c> writes the pictures used by
/// README.md. Runs sandboxed like <c>--screenshot</c> (no device, no settings or
/// library writes):
/// <list type="bullet">
/// <item>the strip drawn as round LEDs (two segments with the gap) for a few scenes,</item>
/// <item>every frame of the bundled sakura animation (turned into a GIF with ffmpeg),</item>
/// <item>the real windows rendered off-screen, shown as connected, into <c>&lt;folder&gt;/&lt;language&gt;/</c>.</item>
/// </list>
/// </summary>
internal static class ReadmeImages
{
    private const int Pitch = 10;           // px per LED
    private const double LedRadius = 3.7;
    private const int Pad = 18;             // around each strip
    private const int SegmentGap = 36;      // between the 60- and 30-column strips

    // Representative readings for the system-monitor picture (no sensors in the sandbox).
    private static readonly SystemMetricsSnapshot SampleMetrics = new() { CpuLoadPercent = 23, GpuTempC = 54 };

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Run(string[] args)
    {
        int i = Array.IndexOf(args, "--readme-images");
        string folder = i + 1 < args.Length ? args[i + 1] : "readme-images";
        Directory.CreateDirectory(folder);
        LanguageSetup.Choose(args, fromSettings: false);

        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .WithLanguageFonts()
            .SetupWithoutStarting();

        WriteStrips(folder);
        WriteAnimationFrames(Path.Combine(folder, "sakura-frames"));
        // Window shots carry text: one folder per language (--lang). The strips and GIF have none.
        string windows = Path.Combine(folder, L.Current);
        Directory.CreateDirectory(windows);
        WriteWindows(windows);
        return 0;
    }

    // ---- the strip as LEDs -------------------------------------------------------

    private static void WriteStrips(string folder)
    {
        var compositor = new Compositor();
        var at = new DateTimeOffset(2026, 12, 15, 22, 25, 0, TimeSpan.FromHours(8));
        void Scene(string name, SceneSelection selection, SystemMetricsSnapshot? metrics = null)
        {
            var profile = SceneCatalog.Build(selection, WeekdayLanguage.English)!;
            byte[] frame = compositor.Render(profile, at, 0, metrics).DeviceFramebuffer;
            Save(DrawStrip(frame), Path.Combine(folder, $"strip-{name}.png"));
        }
        Scene("clock", new SceneSelection { Kind = SceneKind.Clock });
        Scene("date", new SceneSelection { Kind = SceneKind.Date });
        Scene("text", new SceneSelection { Kind = SceneKind.Text });
        Scene("metrics", new SceneSelection { Kind = SceneKind.Metrics }, SampleMetrics);
    }

    private static void WriteAnimationFrames(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(AppContext.BaseDirectory, "Animations", "sakura_frames.json");
        var animation = FrameAnimationLoader.Load(File.ReadAllText(path));
        for (int f = 0; f < animation.Count; f++)
            Save(DrawStrip(animation.DeviceFrames[f]), Path.Combine(folder, $"f{f:D3}.png"));
        Console.Error.WriteLine($"[readme] {animation.Count} animation frames");
    }

    /// <summary>One device frame as the physical strip: lit and dark LEDs on two segments.</summary>
    private static RenderTargetBitmap DrawStrip(byte[] deviceFrame)
    {
        int first = Matrix900.FirstSegmentColumns, total = Matrix900.MatrixWidth, rows = Matrix900.MatrixHeight;
        int segA = first * Pitch + Pad * 2, segB = (total - first) * Pitch + Pad * 2;
        int width = segA + SegmentGap + segB, height = rows * Pitch + Pad * 2;

        var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using var ctx = bitmap.CreateDrawingContext();
        var body = new SolidColorBrush(Color.Parse("#141418"));
        var off = new SolidColorBrush(Color.Parse("#26262c"));
        ctx.DrawRectangle(body, null, new RoundedRect(new Rect(0, 0, segA, height), 10));
        ctx.DrawRectangle(body, null, new RoundedRect(new Rect(segA + SegmentGap, 0, segB, height), 10));

        for (int x = 0; x < total; x++)
        {
            double left = x < first ? Pad + x * Pitch : segA + SegmentGap + Pad + (x - first) * Pitch;
            for (int y = 0; y < rows; y++)
            {
                int s = (y * total + x) * 3;
                byte r = deviceFrame[s], g = deviceFrame[s + 1], b = deviceFrame[s + 2];
                var centre = new Point(left + Pitch / 2.0, Pad + y * Pitch + Pitch / 2.0);
                // An unlit LED is still visible as grey: that is the floor for dim pixels too.
                const byte Floor = 0x26;
                if (r + g + b > 150)
                    ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, r, g, b)), null, centre, LedRadius + 2.2, LedRadius + 2.2);
                var lit = Color.FromRgb(Math.Max(r, Floor), Math.Max(g, Floor), Math.Max(b, Floor));
                ctx.DrawEllipse(r + g + b < 24 ? off : new SolidColorBrush(lit), null, centre, LedRadius, LedRadius);
            }
        }
        return bitmap;
    }

    private static void Save(Bitmap bitmap, string file)
    {
        bitmap.Save(file);
        if (!file.Contains("sakura-frames")) Console.Error.WriteLine($"[readme] {file}");
    }

    // ---- the windows ---------------------------------------------------------------

    private static void Pump(int times = 8)
    {
        for (int k = 0; k < times; k++) { Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); }
    }

    private static void WriteWindows(string folder)
    {
        var vm = new MainViewModel(NullSystemMetricsProvider.Instance, sandbox: true);
        try
        {
            var window = new MainWindow { DataContext = vm };
            window.Show();
            void Capture(Avalonia.Controls.TopLevel w, string name)
            {
                Pump();
                string file = Path.Combine(folder, $"{name}.png");
                w.CaptureRenderedFrame()?.Save(file);
                Console.Error.WriteLine($"[readme] {file}");
            }

            // Not found first: the sandbox has no device, so the guidance appears after a few seconds.
            Thread.Sleep(4500);
            Capture(window, "screen-not-found");

            vm.PresentAsConnectedForImages();
            vm.SelectCardCommand.Execute(vm.Cards.First(c => c.Kind == SceneKind.Clock));
            Capture(window, "screen-main");

            vm.SelectCardCommand.Execute(vm.Cards.First(c => c.Kind == SceneKind.Text));
            vm.TextContent = "hello 你好 this sentence is too long";
            Capture(window, "screen-text-hints");

            vm.SelectCardCommand.Execute(vm.Cards.First(c => c.Kind == SceneKind.Animation));
            Capture(window, "screen-animation");

            var sv = vm.CreateStudio(fresh: true);
            var studio = new StudioWindow(sv) { Width = 1100, Height = 880 };
            studio.Show();
            Capture(studio, "screen-studio");
            studio.Close();

            // Show the language on screen as the chosen one (not "same as Windows", which may differ here).
            var shown = vm.Settings with
            {
                Language = L.Current switch
                {
                    L.SimplifiedChinese => AppLanguage.SimplifiedChinese,
                    L.English => AppLanguage.English,
                    _ => AppLanguage.TraditionalChinese,
                },
            };
            var settings = new SettingsWindow(new SettingsViewModel(shown, _ => { }, () => { }, vm.IsElevatedProcess));
            settings.Show();
            Capture(settings, "screen-settings");
            settings.Close();

            var close = new CloseChoiceWindow();
            close.Show();
            Capture(close, "screen-close-dialog");
            close.Close();

            window.Close();
        }
        finally { vm.Shutdown(); }
    }
}
