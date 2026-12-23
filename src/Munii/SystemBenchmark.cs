using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Munii;

internal sealed record MetricSample(double ElapsedSeconds, double? CpuPercent, double? GpuBusiestEnginePercent,
    double? AvailableMemoryBytes, double? DedicatedGpuBytes, double? SharedGpuBytes, double? DiskLatencyMs, int ProcessCount);

internal sealed record SystemRun(DateTime CapturedUtc, int DurationSeconds, IReadOnlyList<MetricSample> Samples)
{
    public double? Average(Func<MetricSample, double?> metric)
    {
        var values = Samples.Select(metric).Where(n => n.HasValue).Select(n => n!.Value).ToArray();
        return values.Length == 0 ? null : values.Average();
    }
}

internal static partial class GpuCounters
{
    [GeneratedRegex(@"^pid_\d+_(luid_0x[0-9a-f]+_0x[0-9a-f]+_phys_\d+_eng_\d+)(?:_engtype_.+)?(?:#\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Engine();
    [GeneratedRegex(@"^luid_0x[0-9a-f]+_0x[0-9a-f]+_phys_\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Adapter();

    public static double? Busiest(IReadOnlyDictionary<string, double> counters)
    {
        var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in counters)
        {
            var match = Engine().Match(name);
            if (!match.Success || value < 0 || !double.IsFinite(value)) continue;
            string key = match.Groups[1].Value;
            engines[key] = engines.GetValueOrDefault(key) + value;
        }
        return engines.Count == 0 ? null : Math.Clamp(engines.Values.Max(), 0, 100);
    }

    public static double? Memory(IReadOnlyDictionary<string, double> counters)
    {
        var adapters = counters.Where(pair => Adapter().IsMatch(pair.Key) && double.IsFinite(pair.Value) && pair.Value >= 0)
            .Select(pair => pair.Value).ToArray();
        return adapters.Length == 0 ? null : adapters.Sum();
    }
}

internal static class SystemBenchmark
{
    private static PerformanceCounters Create()
    {
        var query = new PerformanceCounters();
        query.Add("cpu", @"\Processor Information(_Total)\% Processor Time");
        query.Add("available", @"\Memory\Available Bytes");
        query.Add("gpu", @"\GPU Engine(*)\Utilization Percentage");
        query.Add("dedicated", @"\GPU Adapter Memory(*)\Dedicated Usage");
        query.Add("shared", @"\GPU Adapter Memory(*)\Shared Usage");
        query.Add("disk", @"\PhysicalDisk(_Total)\Avg. Disk sec/Transfer");
        return query;
    }

    private static MetricSample Sample(PerformanceCounters query, double elapsed)
    {
        bool valid = query.Collect();
        double? cpu = valid ? query.Scalar("cpu") : null;
        var processes = Process.GetProcesses();
        foreach (var process in processes) process.Dispose();
        return new(elapsed, cpu is double percent ? Math.Clamp(percent, 0, 100) : null,
            valid ? GpuCounters.Busiest(query.Instances("gpu")) : null,
            valid ? query.Scalar("available") : null,
            valid ? GpuCounters.Memory(query.Instances("dedicated")) : null,
            valid ? GpuCounters.Memory(query.Instances("shared")) : null,
            valid ? query.Scalar("disk") * 1000 : null, processes.Length);
    }

    public static MetricSample Capture()
    {
        using var query = Create();
        query.Collect();
        Thread.Sleep(1000);
        return Sample(query, 1);
    }

    public static async Task<SystemRun> Run(int seconds, IProgress<int>? progress, CancellationToken cancel)
    {
        if (seconds < 2 || seconds > 300) throw new ArgumentOutOfRangeException(nameof(seconds));
        using var query = Create();
        var started = DateTime.UtcNow;
        var timer = Stopwatch.StartNew();
        var samples = new List<MetricSample>();
        query.Collect();
        for (int i = 1; i <= seconds; i++)
        {
            var wait = TimeSpan.FromSeconds(i) - timer.Elapsed;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            samples.Add(Sample(query, timer.Elapsed.TotalSeconds));
            progress?.Report(i);
        }
        return new(started, seconds, samples);
    }
}
