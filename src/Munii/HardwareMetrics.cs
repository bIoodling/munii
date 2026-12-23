using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Munii;

internal static class HardwareMetrics
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref DisplayDevice display, uint flags);

    public static string CpuUsage()
    {
        if (!GetSystemTimes(out long idleStart, out long kernelStart, out long userStart))
            return "Unavailable";
        Thread.Sleep(250);
        if (!GetSystemTimes(out long idleEnd, out long kernelEnd, out long userEnd))
            return "Unavailable";
        long total = kernelEnd - kernelStart + userEnd - userStart;
        if (total <= 0) return "Unavailable";
        double busy = Math.Clamp(100.0 * (total - (idleEnd - idleStart)) / total, 0, 100);
        return $"{busy:0}%";
    }

    public static string Graphics()
    {
        var adapters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (uint index = 0; ; index++)
        {
            var device = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevices(null, index, ref device, 0)) break;
            const uint mirroring = 8;
            if ((device.Flags & mirroring) == 0 && !string.IsNullOrWhiteSpace(device.Description))
                adapters.Add(device.Description);
        }
        return adapters.Count == 0 ? "Unavailable" : string.Join("\n", adapters);
    }
}
