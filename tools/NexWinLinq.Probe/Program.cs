using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Protocol;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Animation;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

// OpenLinq Matrix Plus hardware probe / CLI (flow-controlled upload, matching the official app).
//
//   (no args) / verify   Non-destructive: encodings + compositor self-test + device list.
//   detect               List connected Matrix900 devices.
//   scenecheck           Headless render check (no device).
//   brightness <10..100> Set brightness.
//   color <#RRGGBB>      Fill the display with a solid color.
//   text <string>        Render text.
//   clock [rainbow]      Show a clock (optionally rainbow-colored).
//   date                 Show today's date.
//   blank                Turn all pixels off.

string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "verify";

switch (cmd)
{
    case "verify":
        VerifyEncodings();
        RenderSelfTest();
        Detect();
        break;

    case "detect":
        Detect();
        break;

    case "scenecheck":
        SceneCheck();
        break;

    case "brightness":
    {
        using var c = Open();
        if (c is null) return 1;
        c.Write(BrightnessProtocol.BuildBrightnessReport(int.Parse(args[1])));
        Thread.Sleep(300);
        Console.WriteLine($"Set brightness {args[1]}%.");
        break;
    }

    case "color":   return UploadScene($"color {args[1]}", ScenePresets.SolidColor(args[1]));
    case "text":    return UploadScene($"text {args[1]}", ScenePresets.Text(args.Length > 1 ? args[1] : "SAKURA"));
    case "clock":   return UploadScene("clock", ScenePresets.Clock(rainbow: args.Length > 1 && args[1] == "rainbow"));
    case "date":    return UploadScene("date", ScenePresets.Date());
    case "blank":   return UploadScene("blank", ScenePresets.Blank());

    case "multi":
    {
        using var c = Open();
        if (c is null) return 1;
        var comp = new Compositor();
        void Up(string name, ProfileConfigV2 p)
        {
            try
            {
                CreatorUploader.Upload(c, comp.Render(p, DateTimeOffset.Now, 0.0).DeviceFramebuffer);
                Console.WriteLine($"  uploaded {name}");
            }
            catch (Exception e) { Console.WriteLine($"  {name} FAILED: {e.Message}"); }
            Thread.Sleep(2000);
        }
        Console.WriteLine("Multi-upload over ONE connection:");
        Up("RED", ScenePresets.SolidColor("#E00000"));
        Up("GREEN", ScenePresets.SolidColor("#00C000"));
        Up("BLUE", ScenePresets.SolidColor("#0000E0"));
        Console.WriteLine("Did RED -> GREEN -> BLUE each show?");
        return 0;
    }

    case "anim":
    {
        if (args.Length < 2) { Console.WriteLine("usage: anim <file.json> [loops] [mirror] [gapMs]"); return 2; }
        string file = args[1];
        int loops = args.Length > 2 && int.TryParse(args[2], out var lp) ? lp : 2;
        bool mirror = args.Any(a => a.Equals("mirror", StringComparison.OrdinalIgnoreCase));
        int gapMs = args.Length > 4 && int.TryParse(args[4], out var g) ? g : 0;
        int maxFrames = args.Length > 5 && int.TryParse(args[5], out var mf) ? mf : int.MaxValue;

        FrameAnimation anim;
        try { anim = FrameAnimationLoader.Load(File.ReadAllText(file)); }
        catch (Exception e) { Console.WriteLine($"Load failed: {e.Message}"); return 1; }
        if (mirror) anim = anim.MirroredHorizontally();

        // How many frames are actually distinct at the device-byte level?
        var hashes = new HashSet<string>();
        foreach (var f in anim.DeviceFrames)
            hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(f)));
        Console.WriteLine($"Loaded {anim.Count} frames @ {anim.Fps:0.##} fps; {hashes.Count} distinct; mirror={mirror}.");
        Console.WriteLine($"First-vs-last identical: {anim.DeviceFrames[0].AsSpan().SequenceEqual(anim.DeviceFrames[^1])}");

        using var c = Open();
        if (c is null) return 1;
        Console.WriteLine($"Playing {loops} loop(s), fully paced (each frame committed before the next)…");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int uploaded = 0;
        int toPlay = Math.Min(anim.Count, maxFrames);
        for (int loop = 0; loop < loops; loop++)
            for (int i = 0; i < toPlay; i++)
            {
                try { CreatorUploader.Upload(c, anim.DeviceFrames[i]); uploaded++; }
                catch (Exception e) { Console.WriteLine($"  frame {i} FAILED: {e.Message}"); }
                Console.WriteLine($"  loop {loop + 1} frame {i}/{toPlay}  ({uploaded} uploaded, {sw.Elapsed.TotalSeconds:0.0}s)");
                if (gapMs > 0) Thread.Sleep(gapMs);
            }
        double fps = uploaded / Math.Max(0.001, sw.Elapsed.TotalSeconds);
        Console.WriteLine($"Done: {uploaded} frames in {sw.Elapsed.TotalSeconds:0.0}s = {fps:0.0} fps effective. Did the panel animate?");
        return 0;
    }

    default:
        Console.WriteLine($"Unknown command: {cmd}");
        return 2;
}

return 0;

static IReportConnection? Open()
{
    var devices = Matrix900Locator.Discover();
    if (devices.Count == 0) { Console.WriteLine("No Matrix900 found (is the official app closed?)."); return null; }
    Console.WriteLine($"Opening {devices[0].DevicePath}");
    return devices[0].Open();
}

static int UploadScene(string label, ProfileConfigV2 profile)
{
    using var c = Open();
    if (c is null) return 1;
    var frame = new Compositor().Render(profile, DateTimeOffset.Now, 0.0).DeviceFramebuffer;
    try
    {
        CreatorUploader.Upload(c, frame);
        Thread.Sleep(200); // let the last chunk settle before closing
        Console.WriteLine($"Uploaded scene: {label}.");
        return 0;
    }
    catch (Exception e)
    {
        Console.WriteLine($"Upload failed: {e.Message}");
        return 1;
    }
}

static void VerifyEncodings()
{
    Console.WriteLine("Brightness encoding (expected from docs/protocol.md):");
    (int pct, byte expected)[] table = { (10, 0x47), (30, 0x5F), (50, 0x77), (60, 0x84), (80, 0x9C), (100, 0xB4) };
    bool ok = true;
    foreach (var (pct, expected) in table)
    {
        byte got = BrightnessProtocol.EncodeBrightness(pct);
        ok &= got == expected;
        Console.WriteLine($"  {pct,3}% -> 0x{got:X2}  (expected 0x{expected:X2}) {(got == expected ? "OK" : "MISMATCH")}");
    }
    Console.WriteLine(ok ? "Encoding OK." : "ENCODING MISMATCH!");
    Console.WriteLine();
}

static void RenderSelfTest()
{
    Console.WriteLine("V2 compositor self-test:");
    var compositor = new Compositor();
    void Check(string name, ProfileConfigV2 p)
    {
        var r = compositor.Render(p, DateTimeOffset.Now, 0.0);
        int lit = 0;
        for (int i = 0; i < r.DeviceFramebuffer.Length; i += 3)
            if (r.DeviceFramebuffer[i] != 0 || r.DeviceFramebuffer[i + 1] != 0 || r.DeviceFramebuffer[i + 2] != 0) lit++;
        Console.WriteLine($"  {name,-6}: {r.DeviceFramebuffer.Length} bytes, {lit} lit");
    }
    Check("clock", ScenePresets.Clock());
    Check("date", ScenePresets.Date());
    Check("text", ScenePresets.Text("SAKURA"));
    Console.WriteLine();
}

static void SceneCheck()
{
    RenderSelfTest();
    Console.WriteLine($"date text now = \"{WidgetRenderers.FormatDate(DateTime.Now, DateFormat.DayMonthFullYear)}\"");
}

static void Detect()
{
    var devices = Matrix900Locator.Discover();
    Console.WriteLine($"Matrix900 devices found: {devices.Count}");
    foreach (var d in devices) Console.WriteLine($"  {d.DevicePath}");
}
