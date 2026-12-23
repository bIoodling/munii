using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed class PerformanceCounters : IDisposable
{
    private const uint Double = 0x200, NoScale = 0x1000, NoCap = 0x8000;
    private const uint MoreData = 0x800007d2;
    private IntPtr query;
    private readonly Dictionary<string, IntPtr> counters = new(StringComparer.Ordinal);

    [StructLayout(LayoutKind.Sequential)]
    private struct Value { public uint Status; public double Number; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Item { public IntPtr Name; public Value Data; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? source, IntPtr userData, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out Value value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    public PerformanceCounters()
    {
        uint result = PdhOpenQuery(null, IntPtr.Zero, out query);
        if (result != 0) throw new InvalidOperationException($"Performance data unavailable (0x{result:X8})");
    }

    public bool Add(string name, string path)
    {
        if (PdhAddEnglishCounter(query, path, IntPtr.Zero, out var counter) != 0) return false;
        counters.Add(name, counter);
        return true;
    }

    public bool Collect() => PdhCollectQueryData(query) == 0;

    public double? Scalar(string name)
    {
        if (!counters.TryGetValue(name, out var counter) ||
            PdhGetFormattedCounterValue(counter, Double | NoScale | NoCap, IntPtr.Zero, out var value) != 0)
            return null;
        return Valid(value) ? value.Number : null;
    }

    private static bool Valid(Value value) => value.Status is 0 or 1 && double.IsFinite(value.Number) && value.Number >= 0;

    public IReadOnlyDictionary<string, double> Instances(string name)
    {
        var output = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (!counters.TryGetValue(name, out var counter)) return output;
        uint size = 0;
        if (PdhGetFormattedCounterArray(counter, Double | NoScale | NoCap, ref size, out _, IntPtr.Zero) != MoreData)
            return output;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (size == 0 || size > 32 * 1024 * 1024) return output;
            uint allocated = size;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint result = PdhGetFormattedCounterArray(counter, Double | NoScale | NoCap, ref size, out uint count, buffer);
                if (result == MoreData) continue;
                if (result != 0) return output;
                int stride = Marshal.SizeOf<Item>();
                if ((ulong)count * (uint)stride > allocated) return output;
                for (int i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<Item>(IntPtr.Add(buffer, i * stride));
                    if (Valid(item.Data) && item.Name != IntPtr.Zero && Marshal.PtrToStringUni(item.Name) is string label)
                        output[label] = item.Data.Number;
                }
                return output;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return output;
    }

    public void Dispose()
    {
        if (query == IntPtr.Zero) return;
        PdhCloseQuery(query);
        query = IntPtr.Zero;
    }
}
