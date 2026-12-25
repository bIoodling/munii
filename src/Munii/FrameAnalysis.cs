using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualBasic.FileIO;

namespace Munii;

internal sealed record FrameStats(int Count, double MeanMs, double AverageFps, double P95Ms, double P99Ms,
    double StandardDeviationMs, double? Low1PercentFps, double? LowPoint1PercentFps);

internal sealed record FrameStream(string Application, string Process, string SwapChain, string Metric,
    IReadOnlyList<double> Intervals, int Excluded)
{
    public override string ToString() => $"{Application} · PID {Process} · {SwapChain} · {Metric} ({Intervals.Count:N0} frames)";
    private FrameStats? cached;
    public FrameStats Statistics() => cached ??= FrameAnalysis.Calculate(Intervals);
}

internal static class FrameAnalysis
{
    public static double OverBudget(IReadOnlyList<double> intervals, int fps)
    {
        if (fps <= 0 || intervals.Count == 0) throw new ArgumentException("A target and measured intervals are required.");
        double budget = 1000d / fps;
        return 100d * intervals.Count(ms => ms > budget) / intervals.Count;
    }

    public static FrameStats Calculate(IReadOnlyList<double> samples)
    {
        if (samples.Count == 0 || samples.Any(v => v <= 0 || v > 1e9 || !double.IsFinite(v)))
            throw new ArgumentException("Frame intervals must be positive, finite measurements");
        var sorted = samples.Order().ToArray();
        double average = sorted.Average();
        double deviation = Math.Sqrt(sorted.Average(t => (t - average) * (t - average)));
        double Percentile(double percentile) => sorted[Math.Max(0, (int)Math.Ceiling(percentile * sorted.Length) - 1)];
        double? Low(double ratio, int minimumSamples)
        {
            if (sorted.Length < minimumSamples) return null;
            int count = (int)Math.Ceiling(sorted.Length * ratio);
            return 1000.0 / sorted.TakeLast(count).Average();
        }
        return new(sorted.Length, average, 1000.0 / average, Percentile(0.95), Percentile(0.99),
            deviation, Low(0.01, 100), Low(0.001, 1000));
    }

    public static IReadOnlyList<FrameStream> ReadPresentMon(string path)
    {
        if (new FileInfo(path).Length > 200_000_000)
            throw new InvalidDataException("Choose a capture smaller than 200 MB.");
        using var parser = new TextFieldParser(path) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var headers = parser.ReadFields() ?? throw new InvalidDataException("The capture has no header");
        int Find(string name) => Array.FindIndex(headers, h => h.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
        int application = Find("Application"), pid = Find("ProcessID"), swapChain = Find("SwapChainAddress");
        if (application < 0 || pid < 0 || swapChain < 0)
            throw new InvalidDataException("PresentMon application, process and swap-chain columns are required.");
        var metrics = new List<(string Name, int Column)>();
        int cpu = Find("MsBetweenAppStart"), legacy = Find("FrameTime"), presents = Find("MsBetweenPresents"), displayed = Find("MsBetweenDisplayChange");
        if (cpu >= 0) metrics.Add(("Application frame interval", cpu));
        else if (legacy >= 0) metrics.Add(("Application frame interval", legacy));
        if (presents >= 0) metrics.Add(("Presented frame interval", presents));
        if (displayed >= 0) metrics.Add(("Displayed frame interval", displayed));
        if (metrics.Count == 0)
            throw new InvalidDataException("No supported frame-time metric was found in the PresentMon CSV.");

        var streams = new Dictionary<(string App, string Pid, string Swap, string Metric), (List<double> Values, int Excluded)>();
        int rows = 0;
        while (!parser.EndOfData)
        {
            if (++rows > 2_000_000) throw new InvalidDataException("Choose a capture with at most two million rows.");
            var fields = parser.ReadFields();
            if (fields is null) continue;
            if (fields.Length != headers.Length) throw new InvalidDataException($"Malformed capture row {rows + 1}");
            foreach (var metric in metrics)
            {
                var key = (fields[application], fields[pid], fields[swapChain], metric.Name);
                if (!streams.TryGetValue(key, out var stream))
                {
                    if (streams.Count >= 10000) throw new InvalidDataException("Too many distinct frame streams in this capture.");
                    stream = (new List<double>(), 0);
                }
                if (double.TryParse(fields[metric.Column], NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                    value > 0 && value <= 1e9 && double.IsFinite(value))
                    stream.Values.Add(value);
                else stream.Excluded++;
                streams[key] = stream;
            }
        }
        var output = streams.Where(entry => entry.Value.Values.Count > 0)
            .Select(entry => new FrameStream(entry.Key.App, entry.Key.Pid, entry.Key.Swap, entry.Key.Metric,
                entry.Value.Values, entry.Value.Excluded))
            .OrderByDescending(stream => stream.Intervals.Count).ThenBy(stream => stream.Application).ToArray();
        foreach (var stream in output) stream.Statistics();
        return output;
    }
}
