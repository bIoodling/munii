using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Munii;

internal static class BenchmarkTests
{
    public static void Run()
    {
        if (FrameAnalysis.OverBudget([5, 1000d / 165, 10, 50], 165) != 50)
            throw new Exception("Frame budget boundary was counted incorrectly.");
        var counters = new Dictionary<string, double>
        {
            ["pid_12_luid_0x00000000_0x00001234_phys_0_eng_0_engtype_3D"] = 25,
            ["pid_13_luid_0x00000000_0x00001234_phys_0_eng_0_engtype_3D"] = 35,
            ["pid_12_luid_0x00000000_0x00001234_phys_0_eng_1_engtype_Copy"] = 50,
            ["invalid"] = 100
        };
        if (GpuCounters.Busiest(counters) != 60 || GpuCounters.Busiest(new Dictionary<string, double>()) is not null)
            throw new Exception("GPU utilization aggregation failed");
        if (GpuCounters.Memory(new Dictionary<string, double>
        {
            ["luid_0x00000000_0x00001234_phys_0"] = 1000,
            ["luid_0x00000000_0x00001234_phys_1"] = 2000,
            ["_Total"] = 3000
        }) != 3000) throw new Exception("GPU memory aggregation included duplicate total");
        var stats = FrameAnalysis.Calculate(Enumerable.Repeat(10.0, 990).Concat(Enumerable.Repeat(20.0, 9)).Append(100).ToArray());
        if (Math.Abs(stats.Low1PercentFps!.Value - 1000.0 / 28) > 0.001 ||
            stats.LowPoint1PercentFps != 10 || stats.P99Ms != 10 || stats.Count != 1000)
            throw new Exception("Frame percentile and slowest-frame calculation failed");
        if (FrameAnalysis.Calculate(new[] { 10d, 20d }).Low1PercentFps is not null)
            throw new Exception("Low FPS should be unavailable for inadequate sample count");
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".csv");
        try
        {
            File.WriteAllText(file, "Application,ProcessID,SwapChainAddress,MsBetweenAppStart,MsBetweenPresents,MsBetweenDisplayChange\n" +
                "\"game, test.exe\",1,0x01,10,12,16\n\"game, test.exe\",1,0x01,20,24,32\n" +
                "\"game, test.exe\",1,0x01,NaN,0,NA\nother.exe,2,0x02,5,6,7\n");
            var streams = FrameAnalysis.ReadPresentMon(file);
            var application = streams.Single(s => s.Application == "game, test.exe" && s.Metric == "Application frame interval");
            if (streams.Count != 6 || application.Excluded != 1 || application.Statistics().Count != 2 ||
                application.Statistics().AverageFps != 1000d / 15)
                throw new Exception("Frame stream separation or CSV parsing failed");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
        var capture = SystemBenchmark.Run(2, null, CancellationToken.None).GetAwaiter().GetResult();
        if (capture.Samples.Count != 2 || capture.Samples.Any(s => s.CpuPercent is < 0 or > 100) ||
            capture.Samples.All(s => s.CpuPercent is null) || capture.Samples.All(s => s.AvailableMemoryBytes is null))
            throw new Exception("Hosted CPU and memory counter sampling failed");
        string gpu = capture.Samples.Any(s => s.GpuBusiestEnginePercent is not null) ? "GPU counters available" : "GPU engine instances unavailable";
        Console.WriteLine("Passed frame analysis, counter aggregation and native system sampling; " + gpu);
    }
}
