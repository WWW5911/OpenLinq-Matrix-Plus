using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

// NexWinLinq hardware probe / CLI.
//
// Usage:
//   (no args)            Non-destructive: verify brightness encodings + list devices. Does NOT touch the display.
//   detect               List connected Matrix900 devices.
//   brightness <10..100> Send a brightness level (visible, reversible).
//   color <#RRGGBB>      Fill the display with a solid color.
//   text <string>        Render text on the display.
//   blank                Turn all pixels off.

string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "verify";

switch (cmd)
{
    case "verify":
        VerifyEncodings();
        RenderSelfTest();
        Detect();
        Console.WriteLine();
        Console.WriteLine("This was a non-destructive check. To change the display, run e.g.:");
        Console.WriteLine("  dotnet run -- brightness 50");
        Console.WriteLine("  dotnet run -- color #FF0000");
        Console.WriteLine("  dotnet run -- text HELLO");
        break;

    case "detect":
        Detect();
        break;

    case "brightness":
        SendReports($"brightness {args[1]}%",
            new[] { BrightnessProtocol.BuildBrightnessReport(int.Parse(args[1])) });
        break;

    case "color":
        SendReports($"solid color {args[1]}",
            CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(Rgb.FromHex(args[1]))));
        break;

    case "text":
        SendReports($"text \"{args[1]}\"",
            CreatorProtocol.BuildUploadReports(BasicRenderer.RenderText(args[1], Rgb.White, Rgb.Black, TextAlign.Center)));
        break;

    case "blank":
        SendReports("blank",
            CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(Rgb.Black)));
        break;

    case "scene":
    {
        // Full V2 pipeline: full-width clock + foreground rainbow, composed and mirrored.
        double animationTime = args.Length > 1 ? double.Parse(args[1]) : 0.0;
        var profile = new ProfileConfigV2
        {
            Canvas = new CanvasConfig { BackgroundColor = "#000000" },
            Effect = new ForegroundRainbowEffect { Speed = 0.15 },
            Regions = new[]
            {
                new RegionConfig
                {
                    Id = "clock", X = 0, Y = 0, Width = 90, Height = 10,
                    Widget = new WidgetConfig(new ClockSettings
                    {
                        Format = ClockFormat.Hour24,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Color = "#FFFFFF",
                    }),
                },
            },
        };
        profile.Validate();
        var result = new Compositor().Render(profile, DateTimeOffset.Now, animationTime);
        SendReports($"scene clock+rainbow (t={animationTime})",
            CreatorProtocol.BuildUploadReports(result.DeviceFramebuffer));
        break;
    }

    case "runner-test":
        return RunnerTest();

    case "doubletap":
    {
        var dd = Matrix900Locator.Discover();
        if (dd.Count == 0) { Console.WriteLine("No device."); return 1; }
        using var cc = dd[0].Open();
        void Write2(Rgb color)
        {
            var reps = CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(color));
            foreach (var r in reps) cc.Write(r);        // first
            System.Threading.Thread.Sleep(120);         // let the OUT endpoint drain
            foreach (var r in reps) cc.Write(r);        // second (commit)
        }
        Console.WriteLine("RED x2...");   Write2(new Rgb(220, 0, 0));   System.Threading.Thread.Sleep(2400);
        Console.WriteLine("GREEN x2..."); Write2(new Rgb(0, 200, 0));   System.Threading.Thread.Sleep(2400);
        Console.WriteLine("BLUE x2...");  Write2(new Rgb(0, 0, 220));   System.Threading.Thread.Sleep(2000);
        Console.WriteLine("Did RED -> GREEN -> BLUE each show?");
        return 0;
    }

    case "show":
    {
        string which = args.Length > 1 ? args[1] : "date";
        ProfileConfigV2 p = which switch
        {
            "clock" => ScenePresets.Clock(),
            "date" => ScenePresets.Date(),
            "text" => ScenePresets.Text(args.Length > 2 ? args[2] : "SAKURA"),
            _ => ScenePresets.SolidColor("#20D0A0"),
        };
        var devs3 = Matrix900Locator.Discover();
        if (devs3.Count == 0) { Console.WriteLine("No device."); return 1; }
        using var c3 = devs3[0].Open();
        var fr = new Compositor().Render(p, DateTimeOffset.Now, 0.0).DeviceFramebuffer;
        foreach (var rep in CreatorProtocol.BuildUploadReports(fr)) c3.Write(rep);
        Console.WriteLine($"Wrote scene '{which}' (write-only). Holding 5s. Watch the panel.");
        System.Threading.Thread.Sleep(5000);
        return 0;
    }

    case "scenecheck":
    {
        var comp = new Compositor();
        void Check(string name, ProfileConfigV2 p)
        {
            try
            {
                var r = comp.Render(p, DateTimeOffset.Now, 0.0);
                int lit = 0;
                for (int i = 0; i < r.DeviceFramebuffer.Length; i += 3)
                    if (r.DeviceFramebuffer[i] != 0 || r.DeviceFramebuffer[i + 1] != 0 || r.DeviceFramebuffer[i + 2] != 0) lit++;
                Console.WriteLine($"  {name,-8}: lit={lit}");
            }
            catch (Exception e) { Console.WriteLine($"  {name,-8}: ERROR {e.GetType().Name}: {e.Message}"); }
        }
        Console.WriteLine("Scene render check (no device):");
        Check("clock", ScenePresets.Clock());
        Check("date", ScenePresets.Date());
        Check("text", ScenePresets.Text("SAKURA"));
        Console.WriteLine($"  date text now = \"{WidgetRenderers.FormatDate(DateTime.Now, DateFormat.DayMonthFullYear)}\"");
        return 0;
    }

    case "twostepnr":
    {
        // Same as twostep but WRITE-ONLY (no echo reads), to test if reading holds the display.
        var devs2 = Matrix900Locator.Discover();
        if (devs2.Count == 0) { Console.WriteLine("No device."); return 1; }
        using var c2 = devs2[0].Open();
        void WriteFrame(Rgb color)
        {
            foreach (var rep in CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(color)))
                c2.Write(rep);
        }
        Console.WriteLine("WRITE-ONLY RED...");   WriteFrame(new Rgb(255, 0, 0)); System.Threading.Thread.Sleep(2500);
        Console.WriteLine("WRITE-ONLY GREEN...");  WriteFrame(new Rgb(0, 255, 0)); System.Threading.Thread.Sleep(2500);
        Console.WriteLine("WRITE-ONLY BLUE...");   WriteFrame(new Rgb(0, 0, 255)); System.Threading.Thread.Sleep(1500);
        Console.WriteLine("Did the panel go RED -> GREEN -> BLUE?");
        return 0;
    }

    case "twostep":
    {
        var devs = Matrix900Locator.Discover();
        if (devs.Count == 0) { Console.WriteLine("No device."); return 1; }
        using var c = devs[0].Open();
        Console.WriteLine("Sending RED...");
        SendReportsOn(c, CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(new Rgb(255, 0, 0))));
        System.Threading.Thread.Sleep(2500);
        Console.WriteLine("Sending GREEN (same open connection)...");
        bool g = SendReportsOn(c, CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(new Rgb(0, 255, 0))));
        System.Threading.Thread.Sleep(2500);
        Console.WriteLine("Sending BLUE (same open connection)...");
        bool b = SendReportsOn(c, CreatorProtocol.BuildUploadReports(BasicRenderer.RenderSolid(new Rgb(0, 0, 255))));
        Console.WriteLine($"green-sent={g} blue-sent={b}. Did the panel go RED -> GREEN -> BLUE?");
        System.Threading.Thread.Sleep(1500);
        return 0;
    }

    case "anim":
    {
        int fps = args.Length > 1 ? int.Parse(args[1]) : 5;
        double seconds = args.Length > 2 ? double.Parse(args[2]) : 6.0;
        string mode = args.Length > 3 ? args[3] : "persistent"; // persistent | reopen | nr (write-only)
        return AnimTest(fps, seconds, mode);
    }

    default:
        Console.WriteLine($"Unknown command: {cmd}");
        return 2;
}

return 0;

static void VerifyEncodings()
{
    Console.WriteLine("Brightness encoding (expected from docs/protocol.md):");
    (int pct, byte expected)[] table =
    {
        (10, 0x47), (30, 0x5F), (50, 0x77), (60, 0x84), (80, 0x9C), (100, 0xB4),
    };
    bool ok = true;
    foreach (var (pct, expected) in table)
    {
        byte got = BrightnessProtocol.EncodeBrightness(pct);
        bool match = got == expected;
        ok &= match;
        Console.WriteLine($"  {pct,3}% -> 0x{got:X2}  (expected 0x{expected:X2}) {(match ? "OK" : "MISMATCH")}");
    }
    Console.WriteLine(ok ? "Encoding OK." : "ENCODING MISMATCH!");
    Console.WriteLine();
}

static int AnimTest(int fps, double seconds, string mode = "persistent")
{
    // Animate a clock + moving rainbow at a fixed rate.
    //   persistent: one open connection, read echoes each frame
    //   reopen:     open/close the handle per frame
    //   nr:         one open connection, WRITE-ONLY (no echo reads)
    bool reopen = mode == "reopen";
    bool writeOnly = mode == "nr";
    var devices = Matrix900Locator.Discover();
    if (devices.Count == 0) { Console.WriteLine("No device found."); return 1; }
    IReportConnection? conn = reopen ? null : devices[0].Open();

    var profile = new ProfileConfigV2
    {
        Canvas = new CanvasConfig { BackgroundColor = "#000000" },
        Effect = new NexWinLinq.Core.Rendering.ForegroundRainbowEffect { Speed = 0.3 },
        Regions = new[]
        {
            new RegionConfig { Id = "clock", X = 0, Y = 0, Width = 90, Height = 10,
                Widget = new WidgetConfig(new ClockSettings { ShowSeconds = true }) },
        },
    };
    profile.Validate();
    var compositor = new Compositor();

    int periodMs = Math.Max(1, 1000 / Math.Max(1, fps));
    Console.WriteLine($"Animating clock+rainbow at {fps} fps for {seconds}s (period {periodMs}ms, mode={mode}). Watch the panel.");
    var sw = System.Diagnostics.Stopwatch.StartNew();
    int frames = 0, ok = 0;
    while (sw.Elapsed.TotalSeconds < seconds)
    {
        double t = sw.Elapsed.TotalSeconds;
        var reports = CreatorProtocol.BuildUploadReports(compositor.Render(profile, DateTimeOffset.Now, t).DeviceFramebuffer);
        if (reopen)
        {
            using var c = devices[0].Open();
            if (SendReportsOn(c, reports)) ok++;
        }
        else if (writeOnly)
        {
            foreach (var rep in reports) conn!.Write(rep);
            ok++;
        }
        else
        {
            if (SendReportsOn(conn!, reports)) ok++;
        }
        frames++;
        int sleep = periodMs - (int)(sw.Elapsed.TotalMilliseconds % periodMs);
        if (sleep > 0 && sleep <= periodMs) System.Threading.Thread.Sleep(sleep);
    }
    conn?.Close();
    Console.WriteLine($"Sent {ok}/{frames} frames over {sw.Elapsed.TotalSeconds:F1}s " +
                      $"(~{frames / sw.Elapsed.TotalSeconds:F1} fps achieved).");
    return 0;
}

static bool SendReportsOn(IReportConnection conn, byte[][] reports)
{
    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
    foreach (var report in reports)
    {
        var remaining = deadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero) return false;
        var echo = conn.Transact(report, TimeSpan.FromMilliseconds(500) is var t && t < remaining ? t : remaining);
        if (echo is null || !echo.AsSpan().SequenceEqual(report)) return false;
    }
    return true;
}

static int RunnerTest()
{
    // Headless test of SceneRunner profile switching with rainbow active.
    // Uses a worker that never finds a device, so SubmitFrame just queues.
    var worker = new NexWinLinq.Core.Hardware.DeviceWorker(
        () => Array.Empty<NexWinLinq.Core.Hardware.Matrix900DeviceHandle>());
    worker.Start();
    using var runner = new NexWinLinq.Core.Runtime.SceneRunner(worker);

    byte[]? latest = null;
    string? lastError = null;
    runner.FrameRendered += f => latest = f;
    runner.RenderError += e => { if (e != null) lastError = e; };

    string Sig(byte[]? f)
    {
        if (f is null) return "none";
        int lit = 0; long sum = 0;
        for (int i = 0; i < f.Length; i += 3)
        {
            if (f[i] != 0 || f[i + 1] != 0 || f[i + 2] != 0) lit++;
            sum += f[i] + f[i + 1] + f[i + 2];
        }
        return $"lit={lit} sum={sum}";
    }

    void Apply(string name, NexWinLinq.Core.Rendering.Scene.ProfileConfigV2 p)
    {
        lastError = null;
        p = p with { Effect = new NexWinLinq.Core.Rendering.ForegroundRainbowEffect { Speed = 0.15 } };
        runner.SetProfile(p);
        System.Threading.Thread.Sleep(250);
        Console.WriteLine($"  {name,-6}: {Sig(latest)}" + (lastError != null ? $"  ERROR: {lastError}" : ""));
    }

    Console.WriteLine("SceneRunner switch test (rainbow on):");
    Apply("clock", NexWinLinq.Core.Rendering.Scene.ScenePresets.Clock());
    Apply("date", NexWinLinq.Core.Rendering.Scene.ScenePresets.Date());
    Apply("text", NexWinLinq.Core.Rendering.Scene.ScenePresets.Text("SAKURA"));
    Apply("clock", NexWinLinq.Core.Rendering.Scene.ScenePresets.Clock());

    worker.Stop();
    return 0;
}

static void RenderSelfTest()
{
    Console.WriteLine("V2 compositor self-test (clock + foreground rainbow):");
    var profile = new ProfileConfigV2
    {
        Canvas = new CanvasConfig { BackgroundColor = "#000000" },
        Effect = new ForegroundRainbowEffect { Speed = 0.15 },
        Regions = new[]
        {
            new RegionConfig
            {
                Id = "clock", X = 0, Y = 0, Width = 90, Height = 10,
                Widget = new WidgetConfig(new ClockSettings { Format = ClockFormat.Hour24 }),
            },
        },
    };
    profile.Validate();
    var compositor = new Compositor();
    foreach (double t in new[] { 0.0, 2.0 })
    {
        var r = compositor.Render(profile, DateTimeOffset.Now, t);
        int lit = 0;
        for (int i = 0; i < r.DeviceFramebuffer.Length; i += 3)
            if (r.DeviceFramebuffer[i] != 0 || r.DeviceFramebuffer[i + 1] != 0 || r.DeviceFramebuffer[i + 2] != 0) lit++;
        Console.WriteLine($"  t={t}: device frame {r.DeviceFramebuffer.Length} bytes, {lit} lit pixels, animated={r.AnimatedContent}");
    }
    Console.WriteLine("  Compositor OK.");
    Console.WriteLine();
}

static void Detect()
{
    var devices = Matrix900Locator.Discover();
    Console.WriteLine($"Matrix900 devices found: {devices.Count}");
    foreach (var d in devices)
        Console.WriteLine($"  {d.DevicePath}");
}

static int SendReports(string label, byte[][] reports)
{
    var devices = Matrix900Locator.Discover();
    if (devices.Count == 0)
    {
        Console.WriteLine("No Matrix900 device found. Is it connected and the official app closed?");
        return 1;
    }

    Console.WriteLine($"Opening {devices[0].DevicePath}");
    using var conn = devices[0].Open();

    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
    int ok = 0;
    for (int i = 0; i < reports.Length; i++)
    {
        var remaining = deadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero) { Console.WriteLine("Deadline exceeded."); return 1; }
        var echo = conn.Transact(reports[i], TimeSpan.FromMilliseconds(500) is var t && t < remaining ? t : remaining);
        if (echo is null || !echo.AsSpan().SequenceEqual(reports[i]))
        {
            Console.WriteLine($"Report {i + 1}/{reports.Length}: echo missing/invalid — aborting.");
            return 1;
        }
        ok++;
    }
    Console.WriteLine($"Sent {ok}/{reports.Length} reports ({label}). Device echoed every report.");
    return 0;
}
