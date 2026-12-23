using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Munii;

internal record Snapshot(string Cpu, string Memory, string Storage, string Processes, string Uptime, string CpuUsage, string Graphics, string LogicalProcessors, string GpuUsage = "…", string VideoMemory = "…", string RecoverySummary = "…")
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Size, Load;
        public ulong Total, Available, PageFile, FreePageFile, Virtual, FreeVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    private static string Read(Func<string?> get)
    {
        try { return get() is { Length: > 0 } value ? value : "Unavailable"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or System.Security.SecurityException or InvalidOperationException
            or System.ComponentModel.Win32Exception) { return "Unavailable"; }
    }

    private static string ReadRecoverySummary()
    {
        var root = SettingCatalog.Root;
        var entries = SettingCatalog.All.Where(entry =>
            File.Exists(Path.Combine(root, entry.JournalFolder, "pending.json"))).ToArray();
        var records = new RecoveryService(root, entries).Inspect();
        int applied = records.Count(record => record.Record is not null && record.Error is null && record.Current == record.Record.Desired);
        return $"{applied} applied · {records.Count - applied} saved or unresolved";
    }

    public static Snapshot Capture()
    {
        var elapsed = TimeSpan.FromMilliseconds(Environment.TickCount64);
        MetricSample? metrics = null;
        try { metrics = SystemBenchmark.Capture(); } catch (InvalidOperationException) { }
        return new(
            Read(() => (Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString", null) as string)?.Trim()),
            Read(() =>
            {
                var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
                if (!GlobalMemoryStatusEx(ref memory)) return null;
                return $"{memory.Load}% used of {memory.Total / 1073741824d:0.#} GB";
            }),
            Read(() =>
            {
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
                return $"{drive.AvailableFreeSpace / 1073741824d:N0} GB free on {drive.Name}";
            }),
            Read(() =>
            {
                var processes = Process.GetProcesses();
                foreach (var process in processes) process.Dispose();
                return processes.Length.ToString("N0");
            }),
            $"{elapsed.Days}d {elapsed.Hours}h {elapsed.Minutes}m",
            metrics?.CpuPercent is double cpu ? $"{cpu:0}%" : Read(HardwareMetrics.CpuUsage), Read(HardwareInventory.Graphics),
            Environment.ProcessorCount.ToString("N0"),
            metrics?.GpuBusiestEnginePercent is double gpu ? $"{gpu:0}% busiest engine" : "Unavailable",
            metrics?.DedicatedGpuBytes is double gpuBytes ? $"{gpuBytes / 1073741824d:N2} GB dedicated used" : "Unavailable",
            Read(ReadRecoverySummary));
    }
}
