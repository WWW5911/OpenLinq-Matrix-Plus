namespace NexWinLinq.Core.Metrics;

/// <summary>A hardware/OS quantity a widget can display.</summary>
public enum MetricKind
{
    CpuLoad,      // percent
    CpuTemp,      // °C
    GpuLoad,      // percent
    GpuTemp,      // °C
    MemoryUsed,   // percent
    FanRpm,       // rpm
}

/// <summary>
/// One immutable sample of system metrics. Any field may be null when a sensor
/// is unavailable (e.g. temperatures without elevated permission, or no GPU).
/// </summary>
public sealed record SystemMetricsSnapshot
{
    public double? CpuLoadPercent { get; init; }
    public double? CpuTempC { get; init; }
    public double? GpuLoadPercent { get; init; }
    public double? GpuTempC { get; init; }
    public double? MemoryUsedPercent { get; init; }
    public double? FanRpm { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;

    public static readonly SystemMetricsSnapshot Empty = new();

    public double? Get(MetricKind kind) => kind switch
    {
        MetricKind.CpuLoad => CpuLoadPercent,
        MetricKind.CpuTemp => CpuTempC,
        MetricKind.GpuLoad => GpuLoadPercent,
        MetricKind.GpuTemp => GpuTempC,
        MetricKind.MemoryUsed => MemoryUsedPercent,
        MetricKind.FanRpm => FanRpm,
        _ => null,
    };

    /// <summary>The natural full-scale range for a metric (used by bar widgets).</summary>
    public static (double Min, double Max) DefaultRange(MetricKind kind) => kind switch
    {
        MetricKind.CpuLoad or MetricKind.GpuLoad or MetricKind.MemoryUsed => (0, 100),
        MetricKind.CpuTemp or MetricKind.GpuTemp => (20, 100),
        MetricKind.FanRpm => (0, 2500),
        _ => (0, 100),
    };

    /// <summary>The conventional unit suffix for a metric.</summary>
    public static string Unit(MetricKind kind) => kind switch
    {
        MetricKind.CpuLoad or MetricKind.GpuLoad or MetricKind.MemoryUsed => "%",
        MetricKind.CpuTemp or MetricKind.GpuTemp => "°",   // degree sign (fonts lack °C)
        MetricKind.FanRpm => "",
        _ => "",
    };

    /// <summary>A short default label for a metric.</summary>
    public static string Label(MetricKind kind) => kind switch
    {
        MetricKind.CpuLoad => "CPU",
        MetricKind.CpuTemp => "CPU",
        MetricKind.GpuLoad => "GPU",
        MetricKind.GpuTemp => "GPU",
        MetricKind.MemoryUsed => "RAM",
        MetricKind.FanRpm => "FAN",
        _ => "",
    };
}

/// <summary>Samples current system metrics. Implementations are host-specific.</summary>
public interface ISystemMetricsProvider : IDisposable
{
    /// <summary>Return the latest metrics. Must be cheap; may return cached values.</summary>
    SystemMetricsSnapshot Sample();
}

/// <summary>A provider that reports nothing — the safe default when no platform provider is set.</summary>
public sealed class NullSystemMetricsProvider : ISystemMetricsProvider
{
    public static readonly NullSystemMetricsProvider Instance = new();
    public SystemMetricsSnapshot Sample() => SystemMetricsSnapshot.Empty;
    public void Dispose() { }
}
