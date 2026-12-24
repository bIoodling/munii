using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Munii;

internal sealed record RawControllerDevice(IntPtr Handle, uint Vendor, uint Product, ushort Usage, string Model)
{
    public override string ToString() => $"{Model} · HID {Vendor:X4}:{Product:X4} · collection {Handle.ToInt64():X}";
}

internal sealed record RawControllerTelemetry(long Reports, int ReportBytes, string Prefix, string Buttons, string Axes);

internal sealed class RawControllerReader : IDisposable
{
    private const uint RawHid = 2, DeviceInfo = 0x2000000b, Preparsed = 0x20000005, InputCommand = 0x10000003;
    private const uint DeviceNotify = 0x2000, Remove = 1, Failure = uint.MaxValue;
    private const int HidSuccess = 0x00110000;
    private readonly HwndSource source;
    private IntPtr selected, preparsed;
    private byte[]? report;
    private long count;
    public event Action? DevicesChanged;
    public string? Error { get; private set; }

    public RawControllerReader(HwndSource source)
    {
        this.source = source;
        Register(source.Handle, DeviceNotify);
        source.AddHook(OnMessage);
    }

    private static void Register(IntPtr window, uint flags)
    {
        var registrations = new[]
        {
            new Registration { Page = 1, Usage = 4, Flags = flags, Target = window },
            new Registration { Page = 1, Usage = 5, Flags = flags, Target = window }
        };
        if (!RegisterRawInputDevices(registrations, (uint)registrations.Length, (uint)Marshal.SizeOf<Registration>()))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static IReadOnlyList<RawControllerDevice> Devices()
    {
        uint size = (uint)Marshal.SizeOf<DeviceListItem>();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            uint count = 0;
            if (GetRawInputDeviceList(null, ref count, size) == Failure)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (count > 4096) throw new InvalidOperationException("Unexpected number of raw input devices.");
            if (count == 0) return Array.Empty<RawControllerDevice>();
            var all = new DeviceListItem[count];
            uint read = GetRawInputDeviceList(all, ref count, size);
            if (read == Failure) continue;
            var devices = new List<RawControllerDevice>();
            for (int i = 0; i < Math.Min(all.Length, (long)read); i++)
            {
                var device = all[i];
                if (device.Type != RawHid) continue;
                IntPtr buffer = Marshal.AllocHGlobal(32);
                try
                {
                    Marshal.WriteInt32(buffer, 32);
                    uint bytes = 32;
                    if (GetRawInputDeviceInfo(device.Handle, DeviceInfo, buffer, ref bytes) == Failure) continue;
                    var info = Marshal.PtrToStructure<DeviceInformation>(buffer);
                    if (info.Page != 1 || info.Usage is not (4 or 5)) continue;
                    devices.Add(new RawControllerDevice(device.Handle, info.Vendor, info.Product, info.Usage,
                        ModelName(info.Vendor, info.Product)));
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            return devices.OrderBy(d => d.Model).ThenBy(d => d.Handle.ToInt64()).ToArray();
        }
        throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private static string ModelName(uint vendor, uint product) => (vendor, product) switch
    {
        (0x045e, 0x02d1 or 0x02dd) => "Xbox One family",
        (0x045e, 0x02e3) => "Xbox Elite",
        (0x045e, 0x02ea or 0x02fd) => "Xbox One S family",
        (0x045e, 0x0b00 or 0x0b05) => "Xbox Elite Series 2",
        (0x045e, 0x0b12 or 0x0b13) => "Xbox Series family",
        (0x054c, 0x05c4 or 0x09cc) => "DualShock 4",
        (0x054c, 0x0ce6) => "DualSense",
        (0x054c, 0x0df2) => "DualSense Edge",
        (0x057e, 0x2009) => "Nintendo Switch Pro",
        (0x057e, 0x2006) => "Nintendo Joy-Con (L)",
        (0x057e, 0x2007) => "Nintendo Joy-Con (R)",
        _ => "Generic HID controller"
    };

    public void Select(RawControllerDevice? device)
    {
        if (selected == (device?.Handle ?? IntPtr.Zero)) return;
        Clear();
        selected = device?.Handle ?? IntPtr.Zero;
        if (selected == IntPtr.Zero) return;
        uint size = 0;
        if (GetRawInputDeviceInfo(selected, Preparsed, IntPtr.Zero, ref size) == Failure || size == 0 || size > 65536)
        {
            Error = "Report descriptor is unavailable.";
            return;
        }
        preparsed = Marshal.AllocHGlobal((int)size);
        if (GetRawInputDeviceInfo(selected, Preparsed, preparsed, ref size) == Failure)
        {
            Marshal.FreeHGlobal(preparsed);
            preparsed = IntPtr.Zero;
            Error = "Report descriptor could not be opened.";
        }
    }

    private void Clear()
    {
        if (preparsed != IntPtr.Zero) Marshal.FreeHGlobal(preparsed);
        preparsed = selected = IntPtr.Zero;
        report = null;
        count = 0;
        Error = null;
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x00fe)
        {
            if (wParam.ToInt64() == 2 && lParam == selected) Clear();
            DevicesChanged?.Invoke();
        }
        if (message != 0x00ff || selected == IntPtr.Zero) return IntPtr.Zero;
        try
        {
            uint headerSize = (uint)Marshal.SizeOf<InputHeader>();
            uint bytes = 0;
            if (GetRawInputData(lParam, InputCommand, IntPtr.Zero, ref bytes, headerSize) == Failure ||
                bytes < headerSize + 8 || bytes > 65536)
                return IntPtr.Zero;
            IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (GetRawInputData(lParam, InputCommand, buffer, ref bytes, headerSize) == Failure || bytes < headerSize + 8) return IntPtr.Zero;
                var header = Marshal.PtrToStructure<InputHeader>(buffer);
                if (header.Type != RawHid || header.Device != selected) return IntPtr.Zero;
                uint reportSize = unchecked((uint)Marshal.ReadInt32(buffer, (int)headerSize));
                uint reports = unchecked((uint)Marshal.ReadInt32(buffer, (int)headerSize + 4));
                if (reportSize == 0 || reports == 0 || reportSize > 65536 || reports > 65536) return IntPtr.Zero;
                long payload = (long)reportSize * reports;
                if (payload > bytes - headerSize - 8) return IntPtr.Zero;
                report ??= new byte[reportSize];
                if (report.Length != reportSize) report = new byte[reportSize];
                int offset = checked((int)(headerSize + 8 + (long)reportSize * (reports - 1)));
                Marshal.Copy(IntPtr.Add(buffer, offset), report, 0, (int)reportSize);
                count += reports;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch (Exception e) { Error = e.Message; }
        // Keep handled false so the standard window procedure can clean up foreground raw input.
        return IntPtr.Zero;
    }

    public RawControllerTelemetry? Telemetry()
    {
        if (report is null) return null;
        string buttons = "Unavailable";
        var axes = new List<string>();
        if (preparsed != IntPtr.Zero)
        {
            uint maximum = Math.Min(128, HidP_MaxUsageListLength(0, 9, preparsed));
            if (maximum > 0)
            {
                var usages = new ushort[maximum];
                if (HidP_GetUsages(0, 9, 0, usages, ref maximum, preparsed, report, (uint)report.Length) == HidSuccess &&
                    maximum <= usages.Length)
                    buttons = maximum == 0 ? "None" : string.Join(", ", usages.Take((int)maximum));
            }
            (ushort Usage, string Name)[] fields =
            [
                (0x30, "X"), (0x31, "Y"), (0x32, "Z"), (0x33, "Rx"), (0x34, "Ry"), (0x35, "Rz"),
                (0x36, "Slider"), (0x37, "Dial"), (0x38, "Wheel"), (0x39, "Hat")
            ];
            foreach (var field in fields)
                if (HidP_GetUsageValue(0, 1, 0, field.Usage, out uint value, preparsed, report, (uint)report.Length) == HidSuccess)
                    axes.Add(field.Name + "=" + value.ToString(CultureInfo.InvariantCulture));
        }
        return new RawControllerTelemetry(count, report.Length, Convert.ToHexString(report.AsSpan(0, Math.Min(12, report.Length))),
            buttons, axes.Count == 0 ? "Unavailable" : string.Join(" · ", axes));
    }

    public void Dispose()
    {
        source.RemoveHook(OnMessage);
        try { Register(IntPtr.Zero, Remove); }
        finally { Clear(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceListItem { public IntPtr Handle; public uint Type; }
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct DeviceInformation
    {
        [FieldOffset(0)] public uint Size;
        [FieldOffset(4)] public uint Type;
        [FieldOffset(8)] public uint Vendor;
        [FieldOffset(12)] public uint Product;
        [FieldOffset(20)] public ushort Page;
        [FieldOffset(22)] public ushort Usage;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Registration { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)]
    private struct InputHeader { public uint Type, Size; public IntPtr Device, Parameter; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputDeviceList([Out] DeviceListItem[]? list, ref uint count, uint size);
    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, IntPtr data, ref uint size);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(Registration[] registrations, uint count, uint size);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr rawInput, uint command, IntPtr data, ref uint bytes, uint headerSize);
    [DllImport("hid.dll")]
    private static extern uint HidP_MaxUsageListLength(int reportType, ushort usagePage, IntPtr preparsedData);
    [DllImport("hid.dll")]
    private static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort collection, [Out] ushort[] usages,
        ref uint length, IntPtr preparsedData, byte[] data, uint reportLength);
    [DllImport("hid.dll")]
    private static extern int HidP_GetUsageValue(int reportType, ushort usagePage, ushort collection, ushort usage,
        out uint value, IntPtr preparsedData, byte[] data, uint reportLength);
}
