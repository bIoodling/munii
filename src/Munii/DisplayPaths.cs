using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Munii;

internal static class DisplayPaths
{
    private const uint ActivePaths = 2, DatabaseCurrent = 4;
    private const int ModeRecordSize = 64;
    private const uint SuppliedConfig = 0x20, Validate = 0x40, Apply = 0x80, SaveToDatabase = 0x200;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct SourcePath
    {
        public Luid Adapter;
        public uint Id, ModeIndex, Status;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct TargetPath
    {
        public Luid Adapter;
        public uint Id, ModeIndex;
        public int Technology;
        public uint Rotation, Scaling, RefreshNumerator, RefreshDenominator, ScanLineOrdering;
        public int Available;
        public uint Status;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct PathInfo
    {
        public SourcePath Source;
        public TargetPath Target;
        public uint Flags;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Type, Size;
        public Luid Adapter;
        public uint Id;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceName
    {
        public Header Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ColorInfo
    {
        public Header Header;
        public uint Flags, Encoding, BitsPerChannel;
    }

    internal sealed record Configuration(PathInfo[] Paths, byte[] Modes)
    {
        public (uint Width, uint Height)? Size(uint index, uint kind, int offset)
        {
            if (index >= Modes.Length / ModeRecordSize) return null;
            int start = checked((int)index * ModeRecordSize);
            if (BitConverter.ToUInt32(Modes, start) != kind) return null;
            return (BitConverter.ToUInt32(Modes, start + offset), BitConverter.ToUInt32(Modes, start + offset + 4));
        }
    }

    internal static Configuration Capture(bool database = false)
    {
        if (Marshal.SizeOf<PathInfo>() != 72 || Marshal.SizeOf<SourceName>() != 84 || Marshal.SizeOf<ColorInfo>() != 32)
            throw new InvalidOperationException("Unexpected native display path layout.");
        uint flags = database ? DatabaseCurrent : ActivePaths;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            Check(GetDisplayConfigBufferSizes(flags, out uint paths, out uint modes));
            if (paths == 0 || paths > 128 || modes == 0 || modes > 512)
                throw new InvalidOperationException("The Windows display path is unavailable or unusually large.");
            var items = new PathInfo[checked((int)paths)];
            IntPtr records = Marshal.AllocHGlobal(checked((int)modes * ModeRecordSize));
            IntPtr topology = database ? Marshal.AllocHGlobal(sizeof(int)) : IntPtr.Zero;
            try
            {
                int result = QueryDisplayConfig(flags, ref paths, items, ref modes, records, topology);
                if (result == 122) continue;
                Check(result);
                if (paths == 0 || modes == 0) throw new InvalidOperationException("The Windows display path is unavailable.");
                var data = new byte[checked((int)modes * ModeRecordSize)];
                Marshal.Copy(records, data, 0, data.Length);
                Array.Resize(ref items, checked((int)paths));
                return new(items, data);
            }
            finally
            {
                Marshal.FreeHGlobal(records);
                if (topology != IntPtr.Zero) Marshal.FreeHGlobal(topology);
            }
        }
        throw new InvalidOperationException("The display configuration continued changing during enumeration.");
    }

    private static string Device(PathInfo path)
    {
        var source = new SourceName
        {
            Header = new Header { Type = 1, Size = (uint)Marshal.SizeOf<SourceName>(), Adapter = path.Source.Adapter, Id = path.Source.Id }
        };
        Check(GetSourceName(ref source));
        return source.Device;
    }

    internal static int UniquePath(Configuration config, DisplayMonitor monitor)
    {
        var indices = Enumerable.Range(0, config.Paths.Length).Where(index =>
            config.Paths[index].Target.Available != 0 &&
            string.Equals(Device(config.Paths[index]), monitor.Device, StringComparison.OrdinalIgnoreCase)).ToArray();
        return indices.Length == 1 ? indices[0] : throw new InvalidOperationException("The display path is not unique.");
    }

    internal static string ScalingName(uint scaling) => scaling switch
    {
        1 => "Identity", 2 => "Centered", 3 => "Stretched", 4 => "Maintain aspect ratio",
        5 => "Vendor custom", 128 => "Driver preferred", _ => "Unknown"
    };

    public static string Describe(DisplayMonitor monitor)
    {
        var config = Capture();
        var path = config.Paths[UniquePath(config, monitor)];
        var source = config.Size(path.Source.ModeIndex, 1, 16);
        var target = config.Size(path.Target.ModeIndex, 2, 40);
        string signal = path.Target.RefreshDenominator == 0 ? "Driver selected" :
            $"{(double)path.Target.RefreshNumerator / path.Target.RefreshDenominator:0.###} Hz";
        string technology = path.Target.Technology switch
        {
            0 => "VGA", 4 => "DVI", 5 => "HDMI", 6 => "LVDS", 10 => "DisplayPort",
            11 => "Embedded DisplayPort", 15 => "Wireless display", 16 => "Indirect wired display",
            17 => "Indirect virtual display", 18 => "DisplayPort over USB", int.MinValue => "Internal", _ => "Other or unknown"
        };
        var color = new ColorInfo
        {
            Header = new Header { Type = 9, Size = (uint)Marshal.SizeOf<ColorInfo>(), Adapter = path.Target.Adapter, Id = path.Target.Id }
        };
        string advanced = "Advanced color information unavailable";
        if (GetColorInfo(ref color) == 0)
        {
            string encoding = color.Encoding switch { 0 => "RGB", 1 => "YCbCr 4:4:4", 2 => "YCbCr 4:2:2", 3 => "YCbCr 4:2:0", 4 => "Intensity", _ => "Unknown" };
            advanced = $"Output color: {encoding} · {color.BitsPerChannel} bits per channel\nAdvanced color: " +
                ((color.Flags & 8) != 0 ? "Blocked by current configuration" : (color.Flags & 2) != 0 ? "Active" :
                    (color.Flags & 1) != 0 ? "Supported, inactive" : "Not reported as supported");
        }
        return $"{technology} · Path refresh: {signal}\n" +
            $"Desktop path: {Format(source)} · Signal active area: {Format(target)}\n" +
            $"Path scaling: {ScalingName(path.Target.Scaling)}\n{advanced}";
    }

    private static string Format((uint Width, uint Height)? value) => value is { } size ? $"{size.Width} × {size.Height}" : "Unavailable";

    internal static void Change(Configuration config, int pathIndex, uint scaling, bool validate, bool persistent = false)
    {
        if (config.Paths.Length != 1 || pathIndex != 0)
            throw new InvalidOperationException("Scaling tests currently require one active display path.");
        var paths = (PathInfo[])config.Paths.Clone();
        paths[pathIndex].Target.Scaling = scaling;
        Send(paths, config.Modes, validate ? SuppliedConfig | Validate : SuppliedConfig | Apply | (persistent ? SaveToDatabase : 0u));
    }

    private static void Send(PathInfo[] paths, byte[] data, uint flags)
    {
        IntPtr modes = Marshal.AllocHGlobal(data.Length);
        try
        {
            Marshal.Copy(data, 0, modes, data.Length);
            Check(SetDisplayConfig((uint)paths.Length, paths, (uint)(data.Length / ModeRecordSize), modes, flags));
        }
        finally { Marshal.FreeHGlobal(modes); }
    }

    internal static bool DifferentModes(Configuration config, int index)
    {
        var path = config.Paths[index];
        var source = config.Size(path.Source.ModeIndex, 1, 16);
        var target = config.Size(path.Target.ModeIndex, 2, 40);
        if (source is null || target is null) return false;
        if (path.Target.Rotation is 2 or 4)
            target = (target.Value.Height, target.Value.Width);
        return source != target;
    }

    private static void Check(int error)
    {
        if (error != 0) throw new Win32Exception(error);
    }

    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint paths,
        [In, Out] PathInfo[] items, ref uint modes, IntPtr records, IntPtr topology);
    [DllImport("user32.dll")] private static extern int SetDisplayConfig(uint paths, [In] PathInfo[] items,
        uint modes, IntPtr records, uint flags);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetSourceName(ref SourceName name);
    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static extern int GetColorInfo(ref ColorInfo info);
}
