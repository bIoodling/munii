using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record DdcControl(string Id, string Name, string Kind, uint Minimum, uint Current, uint Maximum)
{
    // Avoid a completely black or severely washed out test image.
    public uint TrialMinimum => Minimum + (uint)Math.Ceiling((Maximum - Minimum) * 0.2);
}

internal sealed class DdcSetting(string id) : ICompareSetting
{
    private const string BrightnessPrefix = "ddc-brightness-";
    private const string ContrastPrefix = "ddc-contrast-";
    public string Id => id;
    private bool Brightness => id.StartsWith(BrightnessPrefix, StringComparison.Ordinal);
    private string Kind => Brightness ? "Brightness" : "Contrast";

    private static string? Hash(string value)
    {
        string? suffix = value.StartsWith(BrightnessPrefix, StringComparison.Ordinal) ? value[BrightnessPrefix.Length..] :
            value.StartsWith(ContrastPrefix, StringComparison.Ordinal) ? value[ContrastPrefix.Length..] : null;
        return suffix is { Length: 64 } && suffix.All(Uri.IsHexDigit) ? suffix : null;
    }

    public static bool IsIdentifier(string value) => Hash(value) is not null;
    private static string Identity(DisplayMonitor monitor, string prefix) =>
        prefix + DisplaySetting.Identifier(monitor)["display-mode-".Length..];

    private DisplayMonitor Resolve()
    {
        string hash = Hash(id) ?? throw new InvalidOperationException("Invalid physical monitor identity.");
        return new DisplaySetting("display-mode-" + hash).Resolve();
    }

    public DdcControl Inspect()
    {
        var monitor = Resolve();
        using var physical = Physical.Open(monitor.Device);
        var range = physical.Read(Brightness);
        return new(id, monitor.Name, Kind, range.Min, range.Current, range.Max);
    }

    public string Read() => Inspect().Current.ToString(CultureInfo.InvariantCulture);

    public void WriteExpected(string expected, string value) => Update(expected, value);
    public void Write(string value) => Update(null, value);

    private void Update(string? expected, string value)
    {
        uint requested = uint.Parse(value, CultureInfo.InvariantCulture);
        var monitor = Resolve();
        using var physical = Physical.Open(monitor.Device);
        var limits = physical.Read(Brightness);
        if (expected is not null && limits.Current.ToString(CultureInfo.InvariantCulture) != expected)
            throw new InvalidOperationException("Physical monitor changed since preview.");
        if (requested < limits.Min || requested > limits.Max)
            throw new InvalidOperationException("The original level is outside the current monitor range.");
        if (requested == limits.Current) return;
        try
        {
            physical.Write(Brightness, requested);
            if (physical.Read(Brightness).Current != requested)
                throw new InvalidOperationException("The monitor did not accept the requested level.");
        }
        catch
        {
            // Some DDC/CI firmware can clamp values. Revert while the same
            // monitor handle is open; the outer timed journal remains durable.
            if (physical.Read(Brightness).Current != limits.Current)
            {
                physical.Write(Brightness, limits.Current);
                if (physical.Read(Brightness).Current != limits.Current)
                    throw new InvalidOperationException("Monitor restoration failed; recovery data retained.");
            }
            throw;
        }
    }

    public static IReadOnlyList<DdcControl> Available()
    {
        var controls = new List<DdcControl>();
        foreach (var monitor in DisplayEngine.Monitors().Where(m => m.Identity is not null))
        {
            try
            {
                using var physical = Physical.Open(monitor.Device);
                foreach (var brightness in new[] { true, false })
                {
                    try
                    {
                        var limits = physical.Read(brightness);
                        if (limits.Min >= limits.Max || limits.Current < limits.Min || limits.Current > limits.Max) continue;
                        controls.Add(new(Identity(monitor, brightness ? BrightnessPrefix : ContrastPrefix), monitor.Name + (monitor.Primary ? " (primary)" : $" ({monitor.X}, {monitor.Y})"),
                            brightness ? "Brightness" : "Contrast", limits.Min, limits.Current, limits.Max));
                    }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
                }
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        }
        return controls;
    }

    public static IEnumerable<SettingEntry> Saved()
    {
        string root = Path.Combine(SettingCatalog.Root, "display-recovery");
        if (!Directory.Exists(root)) yield break;
        foreach (string path in Directory.EnumerateDirectories(root))
        {
            string name = Path.GetFileName(path);
            if (IsIdentifier(name) && File.Exists(Path.Combine(path, "pending.json")))
            {
                var setting = new DdcSetting(name);
                yield return new(setting, "Monitor " + setting.Kind.ToLowerInvariant(), "Display",
                    "Restores the identified monitor's exact previous DDC/CI value.", Path.Combine("display-recovery", name),
                    "https://learn.microsoft.com/en-us/windows/win32/monitor/monitor-configuration-functions", "Advanced",
                    "Changes monitor image controls where supported by the physical device.");
            }
        }
    }

    private sealed class Physical(IntPtr handle) : IDisposable
    {
        public static Physical Open(string device)
        {
            IntPtr found = IntPtr.Zero;
            MonitorEnum visit = (monitor, _, _, _) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info) && string.Equals(info.Device, device, StringComparison.OrdinalIgnoreCase))
                    found = monitor;
                return true;
            };
            Check(EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, visit, IntPtr.Zero));
            GC.KeepAlive(visit);
            if (found == IntPtr.Zero) throw new InvalidOperationException("The physical monitor is unavailable.");
            Check(GetNumberOfPhysicalMonitorsFromHMONITOR(found, out uint count));
            if (count != 1) throw new InvalidOperationException("The physical monitor mapping is ambiguous.");
            var items = new PhysicalMonitor[1];
            if (!GetPhysicalMonitorsFromHMONITOR(found, 1, items))
            {
                int error = Marshal.GetLastWin32Error();
                if (items[0].Handle != IntPtr.Zero) _ = DestroyPhysicalMonitor(items[0].Handle);
                throw new Win32Exception(error);
            }
            if (items[0].Handle == IntPtr.Zero)
                throw new InvalidOperationException("The display did not return a physical monitor handle.");
            return new(items[0].Handle);
        }

        public (uint Min, uint Current, uint Max) Read(bool brightness)
        {
            Check(GetMonitorCapabilities(handle, out uint caps, out _));
            if ((caps & (brightness ? 2u : 4u)) == 0)
                throw new InvalidOperationException("The monitor did not advertise this DDC/CI capability.");
            uint min, current, max;
            Check(brightness ? GetMonitorBrightness(handle, out min, out current, out max) :
                GetMonitorContrast(handle, out min, out current, out max));
            return (min, current, max);
        }

        public void Write(bool brightness, uint value) =>
            Check(brightness ? SetMonitorBrightness(handle, value) : SetMonitorContrast(handle, value));

        public void Dispose() => _ = DestroyPhysicalMonitor(handle);
    }

    private static void Check(bool success)
    {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool MonitorEnum(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr context);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnum callback, IntPtr context);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] PhysicalMonitor[] items);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitor(IntPtr monitor);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorCapabilities(IntPtr monitor, out uint capabilities, out uint colorTemperatures);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint current, out uint max);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(IntPtr monitor, uint value);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorContrast(IntPtr monitor, out uint min, out uint current, out uint max);
    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorContrast(IntPtr monitor, uint value);
}
