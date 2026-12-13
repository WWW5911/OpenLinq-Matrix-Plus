using NexWinLinq.Core.Hardware;
using NexWinLinq.Core.Metrics;
using NexWinLinq.Core.Rendering;
using NexWinLinq.Core.Rendering.Scene;
using NexWinLinq.Core.Rendering.Widgets;

namespace NexWinLinq.Core.Runtime;

/// <summary>
/// High-level, UI-independent control of the Matrix900 display: it owns a
/// <see cref="DeviceWorker"/> and a <see cref="SceneRunner"/> and turns intent
/// ("show the clock", "apply this profile", "set brightness") into a composed
/// scene on the panel. Both the Avalonia app and the MCP server drive the panel
/// through this one type, so they behave identically.
/// </summary>
public sealed class DisplayController : IDisposable
{
    private readonly DeviceWorker _worker;
    private readonly SceneRunner _runner;
    private readonly ISystemMetricsProvider _metrics;
    private readonly object _gate = new();
    private readonly bool _ownsWorker;

    private Func<ProfileConfigV2> _sceneFactory;
    private string _sceneName = "Clock";
    private bool _rainbow;
    private double _rainbowSpeed = 0.30;
    private int _requestedBrightness = 50;

    public DisplayController(DeviceWorker? worker = null, ISystemMetricsProvider? metrics = null)
    {
        _ownsWorker = worker is null;
        _worker = worker ?? new DeviceWorker();
        _worker.StatusChanged += s => StatusChanged?.Invoke(s);
        if (_ownsWorker) _worker.Start();

        _metrics = metrics ?? NullSystemMetricsProvider.Instance;
        _runner = new SceneRunner(_worker, _metrics);
        _runner.FrameRendered += f => FrameRendered?.Invoke(f);
        _runner.RenderError += m => RenderError?.Invoke(m);

        _sceneFactory = () => ScenePresets.Clock();
        Reapply();
    }

    public event Action<byte[]>? FrameRendered;
    public event Action<DeviceWorkerSnapshot>? StatusChanged;
    public event Action<string?>? RenderError;

    public DeviceWorkerSnapshot Status => _worker.Snapshot;
    public string SceneName { get { lock (_gate) return _sceneName; } }
    public bool RainbowEnabled { get { lock (_gate) return _rainbow; } }
    public double RainbowSpeed { get { lock (_gate) return _rainbowSpeed; } }
    public int RequestedBrightness { get { lock (_gate) return _requestedBrightness; } }

    /// <summary>The profile currently driving the panel (effect included).</summary>
    public ProfileConfigV2 CurrentProfile => _runner.Profile ?? BuildScene();

    // ---- operations -------------------------------------------------------

    public void SetBrightness(int percent)
    {
        _worker.SetBrightness(percent);          // validates and may throw
        lock (_gate) _requestedBrightness = percent;
    }

    public void ShowClock(ClockFormat format = ClockFormat.Hour24, bool showSeconds = false, string color = "#FFFFFF")
        => SetScene("Clock", () => new ProfileConfigV2
        {
            Regions = new[]
            {
                new RegionConfig
                {
                    Id = "clock", X = 0, Y = 0,
                    Width = Protocol.Matrix900.MatrixWidth, Height = Protocol.Matrix900.MatrixHeight,
                    Widget = new WidgetConfig(new ClockSettings { Format = format, ShowSeconds = showSeconds, Color = color }),
                },
            },
        });

    public void ShowDate(DateFormat format = DateFormat.DayMonthFullYear, string color = "#FFFFFF")
        => SetScene("Date", () => ScenePresets.Date(format, color));

    public void ShowText(string content, string color = "#FFFFFF",
        HorizontalAlignment align = HorizontalAlignment.Center)
        => SetScene("Text", () => ScenePresets.Text(content, color, align));

    public void ShowSolidColor(string hex)
        => SetScene("Solid color", () => ScenePresets.SolidColor(hex));

    public void ShowBlank()
        => SetScene("Blank", ScenePresets.Blank);

    public void ShowMetric(MetricKind metric, string? label = null, string color = "#FFFFFF")
        => SetScene("Metric", () => FullCanvasScene("metric",
            new SystemMetricSettings { Metric = metric, Label = label, Color = color }));

    public void ShowMetricBar(MetricKind metric, string color = "#F2A3C3")
        => SetScene("Metric bar", () => FullCanvasScene("bar",
            new MetricBarSettings { Metric = metric, Color = color }));

    public void ShowScrollingText(string content, string color = "#FFFFFF", double speed = 10.0)
        => SetScene("Scrolling text", () => FullCanvasScene("scroll",
            new ScrollingTextSettings { Content = content, Color = color, Speed = speed, Uppercase = true }));

    public void ShowIcon(IconGlyph icon, string color = "#F7B7D2")
        => SetScene("Icon", () => FullCanvasScene("icon",
            new BuiltInIconSettings { Icon = icon, Color = color }));

    /// <summary>Sample the current system metrics (for inspection / telemetry).</summary>
    public SystemMetricsSnapshot SampleMetrics() => _metrics.Sample();

    private static ProfileConfigV2 FullCanvasScene(string id, WidgetSettings settings) => new()
    {
        Regions = new[]
        {
            new RegionConfig
            {
                Id = id, X = 0, Y = 0,
                Width = Protocol.Matrix900.MatrixWidth, Height = Protocol.Matrix900.MatrixHeight,
                Widget = new WidgetConfig(settings),
            },
        },
    };

    /// <summary>Apply a fully-authored profile verbatim (its effect and brightness included).</summary>
    public void ApplyProfile(ProfileConfigV2 profile, string name = "Custom")
    {
        profile.Validate();
        lock (_gate)
        {
            _sceneFactory = () => profile;
            _sceneName = name;
            _rainbow = profile.Effect is ForegroundRainbowEffect;
            if (profile.Effect is ForegroundRainbowEffect r) _rainbowSpeed = r.Speed;
        }
        if (profile.Brightness is int pct)
        {
            try { SetBrightness(pct); } catch { /* device may be absent */ }
        }
        _runner.SetProfile(profile);
    }

    public void SetRainbow(bool enabled, double? speed = null)
    {
        lock (_gate)
        {
            _rainbow = enabled;
            if (speed is double s) _rainbowSpeed = s;
        }
        Reapply();
    }

    // ---- helpers ----------------------------------------------------------

    private void SetScene(string name, Func<ProfileConfigV2> factory)
    {
        lock (_gate)
        {
            _sceneName = name;
            _sceneFactory = factory;
        }
        Reapply();
    }

    private ProfileConfigV2 BuildScene()
    {
        Func<ProfileConfigV2> factory;
        bool rainbow;
        double speed;
        lock (_gate) { factory = _sceneFactory; rainbow = _rainbow; speed = _rainbowSpeed; }
        var profile = factory();
        if (rainbow && profile.Regions.Count > 0)
            profile = profile with { Effect = new ForegroundRainbowEffect { Speed = speed } };
        return profile;
    }

    private void Reapply() => _runner.SetProfile(BuildScene());

    public void Dispose()
    {
        try { _runner.Dispose(); } catch { }
        if (_ownsWorker)
        {
            try { _worker.Stop(); } catch { }
            try { _worker.Dispose(); } catch { }
        }
    }
}
