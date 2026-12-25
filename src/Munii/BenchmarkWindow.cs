using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Munii;

internal sealed class BenchmarkWindow : Window
{
    private readonly ComboBox duration = new() { ItemsSource = new[] { 10, 30, 60 }, SelectedIndex = 0, MinWidth = 90 };
    private readonly Button before = new() { Content = "Capture baseline" };
    private readonly Button after = new() { Content = "Capture comparison" };
    private readonly Button cancel = new() { Content = "Cancel capture", IsEnabled = false };
    private readonly Button saveSystem = new() { Content = "Export system report", IsEnabled = false };
    private readonly TextBlock state = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Grid systemTable = new();
    private readonly Canvas chart = new() { Height = 140, ClipToBounds = true };
    private SystemRun? baseline, comparison;
    private CancellationTokenSource? cancellation;

    private readonly ComboBox frameBefore = new(), frameAfter = new();
    private readonly Grid frameTable = new();
    private readonly TextBlock frameStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button saveFrames = new() { Content = "Export frame report", IsEnabled = false };

    public BenchmarkWindow(Window owner)
    {
        Owner = owner;
        Title = "Benchmark";
        Width = 900;
        Height = 730;
        MinWidth = 650;
        MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var tabs = new TabControl { Margin = new Thickness(22) };
        tabs.Items.Add(new TabItem { Header = "System sampling", Content = SystemPanel() });
        tabs.Items.Add(new TabItem { Header = "Frame-time analysis", Content = FramePanel() });
        Content = tabs;
        before.Click += async (_, _) => await Capture(true);
        after.Click += async (_, _) => await Capture(false);
        cancel.Click += (_, _) => cancellation?.Cancel();
        saveSystem.Click += async (_, _) => await ExportSystem();
        saveFrames.Click += async (_, _) => await ExportFrames();
        frameBefore.SelectionChanged += (_, _) => RenderFrames();
        frameAfter.SelectionChanged += (_, _) => RenderFrames();
        chart.SizeChanged += (_, _) => DrawChart();
        Closing += (_, e) =>
        {
            if (cancellation is not null) { cancellation.Cancel(); e.Cancel = true; }
        };
    }

    private FrameworkElement SystemPanel()
    {
        var stack = new StackPanel { Margin = new Thickness(20) };
        stack.Children.Add(new TextBlock { Text = "Before-and-after system sampling", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Foreground });
        stack.Children.Add(new TextBlock { Text = "Run the same workload in each capture. Samples report actual Windows counters. Missing counters remain unavailable.", TextWrapping = TextWrapping.Wrap, Foreground = Foreground });
        var actions = new WrapPanel { Margin = new Thickness(0, 14, 0, 12) };
        actions.Children.Add(new TextBlock { Text = "Seconds", VerticalAlignment = VerticalAlignment.Center, Foreground = Foreground, Margin = new Thickness(0, 0, 8, 0) });
        actions.Children.Add(duration);
        foreach (var button in new[] { before, after, cancel, saveSystem })
        {
            button.Padding = new Thickness(12, 7, 12, 7);
            button.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(button);
        }
        stack.Children.Add(actions);
        state.Foreground = Foreground;
        stack.Children.Add(state);
        stack.Children.Add(new TextBlock { Text = "CPU utilization across recorded samples (foreground line: baseline; gray line: comparison)", Foreground = Foreground, Margin = new Thickness(0, 12, 0, 4) });
        chart.Background = (Brush)Owner.Resources["Panel"];
        stack.Children.Add(chart);
        stack.Children.Add(systemTable);
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Background };
    }

    private FrameworkElement FramePanel()
    {
        var stack = new StackPanel { Margin = new Thickness(20) };
        stack.Children.Add(new TextBlock { Text = "Compare PresentMon captures", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = Foreground });
        stack.Children.Add(new TextBlock { Text = "Import local CSV files recorded using the same game, scene and settings. Select matching metric streams. Presented, displayed and application frame intervals are separate.", TextWrapping = TextWrapping.Wrap, Foreground = Foreground, Margin = new Thickness(0, 8, 0, 12) });
        foreach (var (label, list) in new[] { ("Baseline capture", frameBefore), ("Comparison capture", frameAfter) })
        {
            stack.Children.Add(new TextBlock { Text = label, Foreground = Foreground });
            var import = new Button { Content = "Import CSV", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 5, 0, 8), HorizontalAlignment = HorizontalAlignment.Left };
            import.Click += async (_, _) => await Import(list);
            stack.Children.Add(import);
            list.Margin = new Thickness(0, 0, 0, 12);
            stack.Children.Add(list);
        }
        frameStatus.Foreground = Foreground;
        stack.Children.Add(frameStatus);
        stack.Children.Add(frameTable);
        saveFrames.HorizontalAlignment = HorizontalAlignment.Left;
        saveFrames.Padding = new Thickness(14, 8, 14, 8);
        saveFrames.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(saveFrames);
        stack.Children.Add(new TextBlock { Text = "Low FPS = 1000 divided by the mean duration of the slowest 1% or 0.1% of frames. At least 100 or 1,000 valid intervals are required. P95/P99 use nearest-rank frame-time percentiles.", TextWrapping = TextWrapping.Wrap, Foreground = Foreground, Margin = new Thickness(0, 10, 0, 0) });
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Background };
    }

    private void Running(bool running)
    {
        before.IsEnabled = after.IsEnabled = duration.IsEnabled = !running;
        cancel.IsEnabled = running;
        saveSystem.IsEnabled = !running && (baseline is not null || comparison is not null);
    }

    private async Task Capture(bool first)
    {
        if (cancellation is not null) return;
        using var source = new CancellationTokenSource();
        cancellation = source;
        Running(true);
        int seconds = (int)duration.SelectedItem;
        var progress = new Progress<int>(completed => state.Text = $"Capturing {completed} / {seconds} seconds …");
        try
        {
            var run = await Task.Run(() => SystemBenchmark.Run(seconds, progress, source.Token));
            if (first) baseline = run; else comparison = run;
            state.Text = $"Captured {run.Samples.Count} samples.";
            RenderSystem();
        }
        catch (OperationCanceledException) { state.Text = "Capture cancelled. Existing results retained."; }
        catch (Exception e) { state.Text = e.Message; }
        finally { cancellation = null; Running(false); }
    }

    private void RenderSystem()
    {
        ResetTable(systemTable);
        TableRow(systemTable, "Metric", "Baseline mean", "Comparison mean");
        AddMetric("CPU utilization", s => s.CpuPercent, "%", 1);
        AddMetric("Busiest GPU engine", s => s.GpuBusiestEnginePercent, "%", 1);
        AddMetric("Available RAM", s => s.AvailableMemoryBytes, "GB", 1073741824);
        AddMetric("Dedicated GPU memory used", s => s.DedicatedGpuBytes, "GB", 1073741824);
        AddMetric("Shared GPU memory used", s => s.SharedGpuBytes, "GB", 1073741824);
        AddMetric("Disk transfer latency", s => s.DiskLatencyMs, "ms", 1);
        AddMetric("Process count", s => s.ProcessCount, "", 1);
        if (baseline is not null && comparison is not null && baseline.DurationSeconds != comparison.DurationSeconds)
            state.Text += " Capture durations differ; compare with care.";
        DrawChart();

        void AddMetric(string label, Func<MetricSample, double?> select, string unit, double divisor)
        {
            string Show(SystemRun? run) => run?.Average(select) is double value ? $"{value / divisor:N2} {unit}" : "Unavailable";
            TableRow(systemTable, label, Show(baseline), Show(comparison));
        }
    }

    private void DrawChart()
    {
        chart.Children.Clear();
        if (chart.ActualWidth < 10) return;
        Draw(baseline, (Brush)Owner.Resources["Ink"]);
        Draw(comparison, Brushes.Gray);
        void Draw(SystemRun? run, Brush brush)
        {
            if (run is null || run.Samples.Count < 2) return;
            Polyline? line = null;
            foreach (var sample in run.Samples)
            {
                if (sample.CpuPercent is not double value) { line = null; continue; }
                if (line is null)
                {
                    line = new Polyline { Stroke = brush, StrokeThickness = 2 };
                    chart.Children.Add(line);
                }
                line.Points.Add(new Point(Math.Clamp(sample.ElapsedSeconds / run.DurationSeconds, 0, 1) * chart.ActualWidth,
                    (1 - Math.Clamp(value, 0, 100) / 100) * chart.Height));
            }
        }
    }

    private async Task Import(ComboBox list)
    {
        var dialog = new OpenFileDialog { Filter = "PresentMon CSV (*.csv)|*.csv", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        list.IsEnabled = false;
        frameStatus.Text = "Reading captured frame intervals…";
        try
        {
            var streams = await Task.Run(() => FrameAnalysis.ReadPresentMon(dialog.FileName));
            list.ItemsSource = streams;
            list.SelectedIndex = streams.Count > 0 ? 0 : -1;
            frameStatus.Text = streams.Count > 0 ? $"{streams.Count} measured streams available." : "No positive frame intervals found.";
            RenderFrames();
        }
        catch (Exception e) { frameStatus.Text = e.Message; }
        finally { list.IsEnabled = true; }
    }

    private void RenderFrames()
    {
        if (frameTable is null) return;
        var first = frameBefore.SelectedItem as FrameStream;
        var second = frameAfter.SelectedItem as FrameStream;
        var a = first?.Statistics();
        var b = second?.Statistics();
        ResetTable(frameTable);
        TableRow(frameTable, "Metric", "Baseline", "Comparison");
        TableRow(frameTable, "Frame interval type", first?.Metric ?? "—", second?.Metric ?? "—");
        TableRow(frameTable, "Valid intervals", a?.Count.ToString("N0") ?? "—", b?.Count.ToString("N0") ?? "—");
        TableRow(frameTable, "Excluded invalid intervals", first?.Excluded.ToString("N0") ?? "—", second?.Excluded.ToString("N0") ?? "—");
        Row("Average interval (ms)", s => s.MeanMs);
        Row("Average FPS", s => s.AverageFps);
        Row("1% low FPS", s => s.Low1PercentFps);
        Row("0.1% low FPS", s => s.LowPoint1PercentFps);
        Row("P95 frame time (ms)", s => s.P95Ms);
        Row("P99 frame time (ms)", s => s.P99Ms);
        Row("Frame-time standard deviation (ms)", s => s.StandardDeviationMs);
        foreach (int target in new[] { 60, 120, 165 })
        {
            string Misses(FrameStream? stream) => stream is null ? "—" :
                $"{FrameAnalysis.OverBudget(stream.Intervals, target):F2}%";
            TableRow(frameTable, $"Over {1000d / target:F2} ms ({target} FPS)", Misses(first), Misses(second));
        }
        string Spikes(FrameStream? stream) => stream is null ? "—" :
            $"{stream.Intervals.Count(ms => ms >= 50):N0} / {stream.Intervals.Max():F1} ms";
        TableRow(frameTable, "Frames ≥50 ms / worst interval", Spikes(first), Spikes(second));
        if (first is not null && second is not null)
            frameStatus.Text = first.Metric == second.Metric && first.Application.Equals(second.Application, StringComparison.OrdinalIgnoreCase)
                ? "Matching application and metric. Verify workload equivalence before interpreting results."
                : "Application or metric differs; these measurements should not be compared directly.";
        saveFrames.IsEnabled = first is not null || second is not null;
        void Row(string name, Func<FrameStats, double?> metric)
        {
            string Show(FrameStats? stats) => stats is not null && metric(stats) is double value ? value.ToString("N2") : "Unavailable";
            TableRow(frameTable, name, Show(a), Show(b));
        }
    }

    private void ResetTable(Grid table)
    {
        table.Children.Clear();
        table.RowDefinitions.Clear();
        table.ColumnDefinitions.Clear();
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition());
        table.ColumnDefinitions.Add(new ColumnDefinition());
    }

    private void TableRow(Grid table, params string[] entries)
    {
        int index = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int col = 0; col < entries.Length; col++)
        {
            var text = new TextBlock { Text = entries[col], Foreground = Foreground, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 7, 6, 7), FontWeight = index == 0 ? FontWeights.SemiBold : FontWeights.Normal };
            Grid.SetRow(text, index);
            Grid.SetColumn(text, col);
            table.Children.Add(text);
        }
    }

    private Task ExportSystem() => Save("munii-system-benchmark.json", new { Baseline = baseline, Comparison = comparison });
    private Task ExportFrames()
    {
        var first = frameBefore.SelectedItem as FrameStream;
        var second = frameAfter.SelectedItem as FrameStream;
        return Save("munii-frame-benchmark.json", new { Baseline = first, BaselineStatistics = first?.Statistics(), Comparison = second, ComparisonStatistics = second?.Statistics() });
    }

    private async Task Save(string filename, object value)
    {
        var dialog = new SaveFileDialog { FileName = filename, Filter = "JSON report (*.json)|*.json", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            await Task.Run(() =>
            {
                using var file = File.Create(dialog.FileName);
                JsonSerializer.Serialize(file, value, new JsonSerializerOptions { WriteIndented = true });
            });
        }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
