using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using NexWinLinq.Core.Metrics;

namespace NexWinLinq.Platform.Windows;

/// <summary>
/// Windows system-metrics provider. Memory load comes from the OS
/// (always available); CPU/GPU temperature, load and fan speed come from
/// LibreHardwareMonitor. Temperature and fan sensors generally require the
/// process to run elevated; when a sensor is unavailable its value is null and
/// widgets show "--" rather than failing.
///
/// Sampling is throttled: the underlying sensors refresh at most about once a
/// second, and <see cref="Sample"/> returns a cached snapshot in between, so a
/// per-second render loop stays cheap.
/// </summary>
public sealed class WindowsSystemMetricsProvider : ISystemMetricsProvider
{
    private readonly object _gate = new();
    private readonly Computer? _computer;
    private readonly TimeSpan _refreshInterval = TimeSpan.FromMilliseconds(900);
    private SystemMetricsSnapshot _cached = SystemMetricsSnapshot.Empty;
    private DateTime _lastRefreshUtc = DateTime.MinValue;
    private bool _disposed;

    public WindowsSystemMetricsProvider()
    {
        try
        {
            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = true,
            };
            _computer.Open();
        }
        catch
        {
            // No driver / no permission: fall back to OS memory only.
            _computer = null;
        }
    }

    public SystemMetricsSnapshot Sample()
    {
        lock (_gate)
        {
            if (_disposed) return SystemMetricsSnapshot.Empty;
            if (DateTime.UtcNow - _lastRefreshUtc < _refreshInterval) return _cached;
            _cached = Refresh();
            _lastRefreshUtc = DateTime.UtcNow;
            return _cached;
        }
    }

    private SystemMetricsSnapshot Refresh()
    {
        double? cpuLoad = null, cpuTemp = null, gpuLoad = null, gpuTemp = null, fan = null;

        if (_computer is not null)
        {
            try
            {
                foreach (var hw in _computer.Hardware)
                {
                    hw.Update();
                    foreach (var sub in hw.SubHardware) sub.Update();

                    switch (hw.HardwareType)
                    {
                        case HardwareType.Cpu:
                            cpuLoad ??= FindLoad(hw, "CPU Total") ?? FindLoad(hw, "CPU Core");
                            cpuTemp ??= FindCpuTemp(hw);
                            break;
                        case HardwareType.GpuNvidia:
                        case HardwareType.GpuAmd:
                        case HardwareType.GpuIntel:
                            gpuLoad ??= FindLoad(hw, "GPU Core") ?? FindLoad(hw, "D3D 3D");
                            gpuTemp ??= FindSensor(hw, SensorType.Temperature, "GPU Core")
                                        ?? MaxSensor(hw, SensorType.Temperature);
                            break;
                        case HardwareType.Motherboard:
                            fan ??= MaxFan(hw);
                            break;
                        default:
                            fan ??= MaxFan(hw);
                            break;
                    }
                }
            }
            catch { /* sensor read failed; keep what we have */ }
        }

        return new SystemMetricsSnapshot
        {
            CpuLoadPercent = cpuLoad,
            CpuTempC = Positive(cpuTemp),   // 0 °C means "no reading" (e.g. not elevated), not a real temperature
            GpuLoadPercent = gpuLoad,
            GpuTempC = Positive(gpuTemp),
            MemoryUsedPercent = ReadMemoryLoadPercent(),
            FanRpm = fan,
            Timestamp = DateTimeOffset.Now,
        };
    }

    // ---- LibreHardwareMonitor helpers ------------------------------------

    private static double? FindSensor(IHardware hw, SensorType type, string nameContains)
    {
        foreach (var s in hw.Sensors)
            if (s.SensorType == type && s.Value is float v && s.Name.Contains(nameContains, StringComparison.OrdinalIgnoreCase))
                return v;
        return null;
    }

    private static double? FindLoad(IHardware hw, string nameContains) => FindSensor(hw, SensorType.Load, nameContains);

    private static double? FindCpuTemp(IHardware hw)
        => FindSensor(hw, SensorType.Temperature, "Package")
           ?? FindSensor(hw, SensorType.Temperature, "Tctl")
           ?? FindSensor(hw, SensorType.Temperature, "Tdie")
           ?? MaxSensor(hw, SensorType.Temperature);

    private static double? MaxSensor(IHardware hw, SensorType type)
    {
        double? best = null;
        foreach (var s in hw.Sensors)
            if (s.SensorType == type && s.Value is float v && (best is null || v > best))
                best = v;
        return best;
    }

    private static double? MaxFan(IHardware hw)
    {
        double? best = null;
        foreach (var s in hw.Sensors)
            if (s.SensorType == SensorType.Fan && s.Value is float v && v > 0 && (best is null || v > best))
                best = v;
        foreach (var sub in hw.SubHardware)
        {
            var f = MaxFan(sub);
            if (f is double fv && (best is null || fv > best)) best = fv;
        }
        return best;
    }

    private static double? Positive(double? value) => value is double v && v > 0 ? v : null;

    // ---- OS memory --------------------------------------------------------

    private static double? ReadMemoryLoadPercent()
    {
        try
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            return GlobalMemoryStatusEx(ref status) ? status.dwMemoryLoad : null;
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            try { _computer?.Close(); } catch { }
        }
    }
}
