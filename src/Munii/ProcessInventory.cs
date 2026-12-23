using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Munii;

internal sealed record ProcessIdentity(int Pid, long Created, string Name);
internal sealed record ProcessRow(ProcessIdentity Identity, double? Cpu, long? WorkingSet, long? PrivateBytes)
{
    public string Name => Identity.Name;
    public int Pid => Identity.Pid;
    public string CpuLabel => Cpu is double value ? $"{value:0.0}%" : "Unavailable";
    public string RamLabel => WorkingSet is long bytes ? $"{bytes / 1048576d:N1} MB" : "Unavailable";
    public string PrivateLabel => PrivateBytes is long bytes ? $"{bytes / 1048576d:N1} MB" : "Unavailable";
}

internal static class ProcessInventory
{
    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);

    private sealed record Sample(ProcessIdentity Identity, long CpuTicks, long Stamp, long? WorkingSet, long? PrivateBytes);

    private static Dictionary<int, Sample> SampleProcesses()
    {
        var samples = new Dictionary<int, Sample>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var identity = new ProcessIdentity(process.Id, process.StartTime.ToFileTimeUtc(), process.ProcessName);
                    long cpu = process.TotalProcessorTime.Ticks;
                    samples.Add(process.Id, new(identity, cpu, Stopwatch.GetTimestamp(),
                        ReadMemory(() => process.WorkingSet64), ReadMemory(() => process.PrivateMemorySize64)));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return samples;
    }

    private static long? ReadMemory(Func<long> read)
    {
        try { return read(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return null; }
    }

    public static IReadOnlyList<ProcessRow> Capture()
    {
        var previous = SampleProcesses();
        Thread.Sleep(500);
        var current = SampleProcesses();
        uint processors = GetActiveProcessorCount(ushort.MaxValue);
        if (processors == 0) processors = (uint)Environment.ProcessorCount;
        return current.Values.Select(sample =>
        {
            double? cpu = null;
            if (previous.TryGetValue(sample.Identity.Pid, out var prior) && prior.Identity.Created == sample.Identity.Created)
            {
                double elapsed = (sample.Stamp - prior.Stamp) / (double)Stopwatch.Frequency;
                if (elapsed > 0) cpu = Math.Clamp((sample.CpuTicks - prior.CpuTicks) / (double)TimeSpan.TicksPerSecond / elapsed / processors * 100, 0, 100);
            }
            return new ProcessRow(sample.Identity, cpu, sample.WorkingSet, sample.PrivateBytes);
        }).OrderByDescending(row => row.Cpu ?? -1).ThenByDescending(row => row.WorkingSet ?? 0).ToArray();
    }
}
