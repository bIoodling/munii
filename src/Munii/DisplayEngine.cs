using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record DisplayMode(int Width, int Height, int Hertz, int Bits, int Orientation)
{
    public override string ToString() => $"{Width} × {Height} · {Hertz} Hz" + (Orientation switch
    {
        1 => " · Portrait",
        2 => " · Inverted landscape",
        3 => " · Inverted portrait",
        _ => ""
    });
}

internal sealed record DisplayMonitor(string Device, string Name, string Adapter, bool Primary, int X, int Y, DisplayMode Current, string? Identity = null)
{
    public override string ToString() => Name + (Primary ? " (primary)" : "");
}

internal static class DisplayEngine
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Device
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public ushort SpecVersion, DriverVersion, Size, Extra;
        public uint Fields;
        public int PositionX, PositionY;
        public uint Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public ushort LogPixels;
        public uint BitsPerPel, Width, Height, Flags, Frequency, IcmMethod, IcmIntent,
            MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string? device, uint index, ref Device item, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettings(string device, int index, ref DevMode mode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string device, ref DevMode mode, IntPtr window, uint flags, IntPtr lParam);

    private static Device NewDevice() => new() { Size = Marshal.SizeOf<Device>() };
    private static DevMode NewMode() => new() { Size = (ushort)Marshal.SizeOf<DevMode>() };
    private static DisplayMode Convert(DevMode mode) =>
        new((int)mode.Width, (int)mode.Height, (int)mode.Frequency, (int)mode.BitsPerPel, (int)mode.Orientation);

    private static DevMode Current(string device)
    {
        var mode = NewMode();
        if (!EnumDisplaySettings(device, -1, ref mode))
            throw new InvalidOperationException("Current display mode unavailable");
        return mode;
    }

    public static IReadOnlyList<DisplayMonitor> Monitors()
    {
        var monitors = new List<DisplayMonitor>();
        for (uint index = 0; ; index++)
        {
            var adapter = NewDevice();
            if (!EnumDisplayDevices(null, index, ref adapter, 0)) break;
            if ((adapter.Flags & 1) == 0 || (adapter.Flags & 8) != 0) continue;
            var mode = NewMode();
            if (!EnumDisplaySettings(adapter.Name, -1, ref mode)) continue;
            var monitor = NewDevice();
            bool found = EnumDisplayDevices(adapter.Name, 0, ref monitor, 1);
            var additional = NewDevice();
            bool sharedSource = EnumDisplayDevices(adapter.Name, 1, ref additional, 1);
            string name = found &&
                !string.IsNullOrWhiteSpace(monitor.Description) ? monitor.Description : adapter.Name;
            monitors.Add(new(adapter.Name, name, adapter.Description, (adapter.Flags & 4) != 0,
                mode.PositionX, mode.PositionY, Convert(mode), found && !sharedSource && !string.IsNullOrWhiteSpace(monitor.Id) ? monitor.Id : null));
        }
        return monitors;
    }

    public static DisplayMode Read(string device) => Convert(Current(device));

    public static IReadOnlyList<DisplayMode> Modes(string device)
    {
        var current = Current(device);
        var modes = StandardModes(device, current).OrderByDescending(m => m.Width)
            .ThenByDescending(m => m.Height).ThenByDescending(m => m.Hertz).ToList();
        for (int orientation = 0; orientation <= 3; orientation++)
        {
            var mode = Rotate(Convert(current), orientation);
            if (mode.Orientation == current.Orientation) continue;
            try { Test(device, mode); modes.Add(mode); }
            catch (InvalidOperationException) { }
        }
        return modes;
    }

    private static HashSet<DisplayMode> StandardModes(string device, DevMode current)
    {
        var modes = new HashSet<DisplayMode> { Convert(current) };
        for (int index = 0; ; index++)
        {
            var mode = NewMode();
            if (!EnumDisplaySettings(device, index, ref mode)) break;
            if (mode.Width > 0 && mode.Height > 0 && mode.BitsPerPel == current.BitsPerPel &&
                mode.Orientation == current.Orientation)
                modes.Add(Convert(mode));
        }
        return modes;
    }

    private static DisplayMode Rotate(DisplayMode current, int orientation) =>
        (current.Orientation & 1) == (orientation & 1) ? current with { Orientation = orientation } :
            current with { Orientation = orientation, Width = current.Height, Height = current.Width };

    public static void Test(string device, DisplayMode desired)
    {
        var mode = Prepare(device, desired);
        int result = ChangeDisplaySettingsEx(device, ref mode, IntPtr.Zero, 2, IntPtr.Zero);
        if (result != 0) throw new InvalidOperationException($"Windows rejected the display mode ({result})");
    }

    public static DisplayMode Registered(string device)
    {
        var mode = NewMode();
        if (!EnumDisplaySettings(device, -2, ref mode))
            throw new InvalidOperationException("Saved display mode unavailable");
        return Convert(mode);
    }

    public static void Set(string device, DisplayMode desired, bool persistent)
    {
        var mode = Prepare(device, desired);
        int result = ChangeDisplaySettingsEx(device, ref mode, IntPtr.Zero, persistent ? 1u : 0u, IntPtr.Zero);
        if (result != 0) throw new InvalidOperationException($"Windows did not apply the display mode ({result})");
        if (Read(device) != desired || (persistent && Registered(device) != desired))
            throw new InvalidOperationException("Windows display mode verification failed");
    }

    private static DevMode Prepare(string device, DisplayMode desired)
    {
        var current = Current(device);
        if (desired.Orientation < 0 || desired.Orientation > 3 || current.BitsPerPel != desired.Bits)
            throw new InvalidOperationException("The requested mode is unavailable for this display");
        bool rotation = current.Orientation != desired.Orientation;
        if (rotation ? Rotate(Convert(current), desired.Orientation) != desired : !StandardModes(device, current).Contains(desired))
            throw new InvalidOperationException("The requested mode is unavailable for this display");
        current.Width = checked((uint)desired.Width);
        current.Height = checked((uint)desired.Height);
        current.Frequency = checked((uint)desired.Hertz);
        current.Orientation = checked((uint)desired.Orientation);
        current.Fields = 0x80000 | 0x100000 | 0x400000 | (rotation || (current.Fields & 0x80) != 0 ? 0x80u : 0u);
        return current;
    }

    internal static int NativeModeSize => Marshal.SizeOf<DevMode>();
}
