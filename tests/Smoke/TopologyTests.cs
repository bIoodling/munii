using System;
using System.Buffers.Binary;
using System.Linq;
using Munii;

internal static class TopologyTests
{
    private static byte[] Core(byte efficiency, ulong mask)
    {
        var bytes = new byte[48];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 48);
        bytes[9] = efficiency;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(30), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(32), mask);
        return bytes;
    }

    public static void Run()
    {
        var data = Core(1, 3).Concat(Core(0, 4)).Concat(Core(0, 8)).ToArray();
        var simulated = ProcessorTopology.Parse(data, 8);
        if (!simulated.Heterogeneous || simulated.Cores.Count != 3 || simulated.LogicalProcessors != 4)
            throw new Exception("Hybrid core classification failed");
        try { ProcessorTopology.Parse(data.AsSpan(0, 47), 8); throw new Exception("Invalid topology accepted"); }
        catch (FormatException) { }
        var live = ProcessorTopology.Read();
        if (live.Cores.Count < 1 || live.LogicalProcessors < live.Cores.Count || live.Packages < 1)
            throw new Exception("Native topology invalid");
        var adapters = GraphicsInventory.Read();
        if (adapters.Count == 0 || adapters.Any(a => string.IsNullOrWhiteSpace(a.Name)))
            throw new Exception("DXGI adapter enumeration failed");
        Console.WriteLine($"Passed native processor topology ({live.Cores.Count} cores) and DXGI adapter enumeration ({adapters.Count})");
    }
}
