using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace Munii;

internal sealed record CpuCore(byte EfficiencyClass, int LogicalProcessors);
internal sealed record CpuCache(byte Level, uint Type, uint Bytes, ushort LineSize);
internal sealed record CpuTopology(IReadOnlyList<CpuCore> Cores, IReadOnlyList<CpuCache> Caches, int Packages, int Dies, int Modules)
{
    public int LogicalProcessors => Cores.Sum(c => c.LogicalProcessors);
    public bool Heterogeneous => Cores.Select(c => c.EfficiencyClass).Distinct().Count() > 1;

    public string Describe()
    {
        var classes = Cores.GroupBy(c => c.EfficiencyClass).OrderByDescending(g => g.Key)
            .Select(g => $"Efficiency class {g.Key}: {g.Count()} cores / {g.Sum(c => c.LogicalProcessors)} logical processors");
        var caches = Caches.GroupBy(c => (c.Level, c.Type, c.Bytes)).OrderBy(g => g.Key.Level)
            .Select(g => $"L{g.Key.Level} {CacheType(g.Key.Type)}: {g.Count()} × {g.Key.Bytes / 1024d:N0} KB");
        return $"{Cores.Count} active cores · {LogicalProcessors} logical processors · {Packages} packages" +
            (Dies > 0 ? $" · {Dies} reported dies" : "") + (Modules > 0 ? $" · {Modules} reported modules" : "") +
            "\n" + string.Join("\n", classes) +
            (Caches.Count > 0 ? "\n" + string.Join("\n", caches) : "");
    }

    private static string CacheType(uint type) => type switch { 0 => "unified", 1 => "instruction", 2 => "data", 3 => "trace", _ => "cache" };
}

internal static class ProcessorTopology
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref uint length);

    public static CpuTopology Read()
    {
        uint size = 0;
        if (GetLogicalProcessorInformationEx(0xffff, IntPtr.Zero, ref size) ||
            Marshal.GetLastWin32Error() != 122 || size == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (size > 32 * 1024 * 1024) throw new InvalidOperationException("Processor topology response is unexpectedly large");
            IntPtr buffer = Marshal.AllocHGlobal(checked((int)size));
            try
            {
                if (GetLogicalProcessorInformationEx(0xffff, buffer, ref size))
                {
                    var bytes = new byte[size];
                    Marshal.Copy(buffer, bytes, 0, bytes.Length);
                    return Parse(bytes, IntPtr.Size);
                }
                if (Marshal.GetLastWin32Error() != 122) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        throw new InvalidOperationException("Processor topology changed while querying");
    }

    internal static CpuTopology Parse(ReadOnlySpan<byte> data, int pointerSize)
    {
        if (pointerSize is not (4 or 8)) throw new ArgumentOutOfRangeException(nameof(pointerSize));
        var cores = new List<CpuCore>();
        var caches = new List<CpuCache>();
        int packages = 0, dies = 0, modules = 0;
        int offset = 0;
        int groupSize = pointerSize + 8;
        while (offset < data.Length)
        {
            if (data.Length - offset < 8) throw new FormatException("Truncated processor relationship");
            var header = data[offset..];
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(header);
            int size = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(header[4..]));
            if (size < 8 || size > header.Length) throw new FormatException("Invalid processor relationship size");
            var record = header[..size];
            if (type == 0)
            {
                if (size < 32) throw new FormatException("Invalid processor relationship");
                int groups = BinaryPrimitives.ReadUInt16LittleEndian(record[30..]);
                if (groups == 0 || 32 + groups * groupSize > size)
                    throw new FormatException("Invalid processor affinity count");
                int logical = 0;
                for (int group = 0; group < groups; group++)
                {
                    var mask = record[(32 + group * groupSize)..];
                    logical += pointerSize == 8 ? BitOperations.PopCount(BinaryPrimitives.ReadUInt64LittleEndian(mask))
                        : BitOperations.PopCount(BinaryPrimitives.ReadUInt32LittleEndian(mask));
                }
                if (logical == 0) throw new FormatException("Empty processor core affinity");
                cores.Add(new(record[9], logical));
            }
            else if (type == 2)
            {
                if (size < 20) throw new FormatException("Invalid cache relationship");
                caches.Add(new(record[8], BinaryPrimitives.ReadUInt32LittleEndian(record[16..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(record[12..]), BinaryPrimitives.ReadUInt16LittleEndian(record[10..])));
            }
            else if (type == 3) packages++;
            else if (type == 5) dies++;
            else if (type == 7) modules++;
            offset += size;
        }
        if (cores.Count == 0) throw new FormatException("No processor cores reported");
        return new(cores, caches, packages, dies, modules);
    }

    public static string Instructions()
    {
        var features = new List<string>();
        if (Sse2.IsSupported) features.Add("SSE2");
        if (Sse42.IsSupported) features.Add("SSE4.2");
        if (Avx.IsSupported) features.Add("AVX");
        if (Avx2.IsSupported) features.Add("AVX2");
        if (Avx512F.IsSupported) features.Add("AVX-512F");
        if (Fma.IsSupported) features.Add("FMA");
        if (Bmi2.IsSupported) features.Add("BMI2");
        if (AdvSimd.IsSupported) features.Add("AdvSIMD");
        if (System.Runtime.Intrinsics.X86.Aes.IsSupported || System.Runtime.Intrinsics.Arm.Aes.IsSupported) features.Add("AES");
        return features.Count == 0 ? "No queried instruction extensions reported" : string.Join(" · ", features);
    }
}
