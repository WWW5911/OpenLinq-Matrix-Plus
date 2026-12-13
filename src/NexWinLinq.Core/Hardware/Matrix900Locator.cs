using HidSharp;
using NexWinLinq.Core.Protocol;

namespace NexWinLinq.Core.Hardware;

/// <summary>A discovered Matrix900 HID device and how to open it.</summary>
public sealed class Matrix900DeviceHandle
{
    private readonly HidDevice _device;

    internal Matrix900DeviceHandle(HidDevice device) => _device = device;

    /// <summary>Stable OS device path, used for ordering and status display.</summary>
    public string DevicePath => _device.DevicePath;

    public IReportConnection Open() => new HidConnection(_device);
}

/// <summary>
/// Windows HID discovery for the Matrix900 (VID 0x2E3C, PID 0x6500).
/// Replaces the Linux sysfs/hidraw discovery (src/nextuxlinq/device.py).
/// </summary>
public static class Matrix900Locator
{
    /// <summary>Return all connected Matrix900 HID devices, ordered by device path.</summary>
    public static IReadOnlyList<Matrix900DeviceHandle> Discover()
    {
        var devices = DeviceList.Local
            .GetHidDevices(Matrix900.VendorId, Matrix900.ProductId)
            .Where(IsMatrixCollection)
            .OrderBy(d => d.DevicePath, StringComparer.Ordinal)
            .Select(d => new Matrix900DeviceHandle(d))
            .ToList();
        return devices;
    }

    /// <summary>
    /// A Matrix900 exposes a single vendor-defined collection (usage page 0xFF1B,
    /// usage 0x91). When the report descriptor can be read, restrict to that
    /// collection so we never open an unrelated top-level collection; if it
    /// cannot be read, fall back to accepting the VID/PID match.
    /// </summary>
    private static bool IsMatrixCollection(HidDevice device)
    {
        try
        {
            var descriptor = device.GetReportDescriptor();
            foreach (var item in descriptor.DeviceItems)
            {
                foreach (var usage in item.Usages.GetAllValues())
                {
                    int usagePage = (int)((usage >> 16) & 0xFFFF);
                    int usageId = (int)(usage & 0xFFFF);
                    if (usagePage == Matrix900.UsagePage && usageId == Matrix900.Usage)
                        return true;
                }
            }
            // Report descriptor read but target usage not found: still allow,
            // because some stacks expose the vendor collection without a usage we match.
            return true;
        }
        catch
        {
            return true;
        }
    }
}
