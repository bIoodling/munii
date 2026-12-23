using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record GraphicsAdapter(string Name, uint VendorId, uint DeviceId, ulong DedicatedBytes, ulong SharedBytes, bool Software)
{
    public string Vendor => VendorId switch { 0x10de => "NVIDIA", 0x1002 => "AMD", 0x8086 => "Intel", 0x5143 => "Qualcomm", _ => "Other or virtual" };
    public string Describe() => $"{Name} · {Vendor}" + (Software ? " · software renderer" : "") +
        $"\nDedicated video memory: {DedicatedBytes / 1073741824d:N2} GB · Shared limit: {SharedBytes / 1073741824d:N2} GB";
}

internal static class GraphicsInventory
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, Subsystem, Revision;
        public nuint DedicatedVideo, DedicatedSystem, SharedSystem;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapters1(IntPtr factory, uint index, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDesc1(IntPtr adapter, out AdapterDescription description);

    private static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

    public static IReadOnlyList<GraphicsAdapter> Read()
    {
        var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref id, out IntPtr factory));
        var adapters = new List<GraphicsAdapter>();
        try
        {
            var enumerate = Method<EnumAdapters1>(factory, 12);
            for (uint index = 0; ; index++)
            {
                int hr = enumerate(factory, index, out var adapter);
                if (hr == unchecked((int)0x887a0002)) break;
                Marshal.ThrowExceptionForHR(hr);
                try
                {
                    var describe = Method<GetDesc1>(adapter, 10);
                    Marshal.ThrowExceptionForHR(describe(adapter, out var result));
                    adapters.Add(new(result.Description, result.VendorId, result.DeviceId, (ulong)result.DedicatedVideo,
                        (ulong)result.SharedSystem, (result.Flags & 2) != 0));
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        return adapters;
    }
}
