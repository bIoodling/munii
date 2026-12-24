using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Munii;

internal sealed class MouseDiagnosticsWindow : ModuleWindow
{
    private const int WmInput = 0x00ff;
    private const uint RidInput = 0x10000003;
    private const uint RidiDeviceName = 0x20000007;
    private const uint RidevRemove = 0x00000001;
    private const int BufferCapacity = 128;
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<RawInputHeader>();
    private static readonly uint MouseSize = (uint)Marshal.SizeOf<RawMouse>();

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct RawMouse
    {
        [FieldOffset(0)] public ushort Flags;
        [FieldOffset(4)] public ushort ButtonFlags;
        [FieldOffset(6)] public short ButtonData;
        [FieldOffset(8)] public uint RawButtons;
        [FieldOffset(12)] public int LastX;
        [FieldOffset(16)] public int LastY;
        [FieldOffset(20)] public uint ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);

    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, StringBuilder? data, ref uint size);

    private sealed class MouseSample(string label)
    {
        private const int IntervalLimit = 150_000;
        public string Label { get; } = label;
        public long Reports { get; private set; }
        public long Motion { get; private set; }
        public long AbsoluteReports { get; private set; }
        public long ButtonReports { get; private set; }
        public long X { get; private set; }
        public long Y { get; private set; }
        public double PathCounts { get; private set; }
        private long first;
        private long previous;
        private long latest;
        private double intervalSum;
        private long intervalCount;
        private readonly List<double> intervals = new();
        public Queue<Point> Recent { get; } = new();

        public void Receive(RawMouse mouse, long tick)
        {
            if (Reports == 0) first = tick;
            if (previous != 0)
            {
                double delta = (tick - previous) * 1000d / Stopwatch.Frequency;
                intervalCount++;
                intervalSum += delta;
                if (intervals.Count < IntervalLimit) intervals.Add(delta);
            }
            previous = latest = tick;
            Reports++;
            if (mouse.ButtonFlags != 0) ButtonReports++;
            if ((mouse.Flags & 1) != 0) { AbsoluteReports++; return; }
            if (mouse.LastX == 0 && mouse.LastY == 0) return;
            Motion++;
            X += mouse.LastX;
            Y += mouse.LastY;
            PathCounts += Math.Sqrt((double)mouse.LastX * mouse.LastX + (double)mouse.LastY * mouse.LastY);
            if (Recent.Count == 0) Recent.Enqueue(new Point(0, 0));
            Recent.Enqueue(new Point(X, Y));
            if (Recent.Count > 512) Recent.Dequeue();
        }

        public string Summary(bool includePercentiles)
        {
            var lines = new List<string>
            {
                $"Reports: {Reports:N0}   Relative motion: {Motion:N0}   Button/wheel: {ButtonReports:N0}",
                $"Net counts: X {X:N0}, Y {Y:N0}   Travel: {PathCounts:N0} counts"
            };
            if (AbsoluteReports > 0) lines.Add($"Absolute-coordinate reports: {AbsoluteReports:N0} (excluded from relative motion).");
            if (Reports > 1 && latest > first)
                lines.Add($"Observed delivery rate: {(Reports - 1) * (double)Stopwatch.Frequency / (latest - first):N0} reports/s");
            if (intervalCount > 0)
            {
                string metrics = $"Mean arrival interval: {intervalSum / intervalCount:N3} ms";
                if (includePercentiles)
                {
                    var sorted = intervals.OrderBy(v => v).ToArray();
                    double Quantile(double p) => sorted[(int)Math.Clamp(Math.Ceiling(sorted.Length * p) - 1, 0, sorted.Length - 1)];
                    metrics += $"   Median: {Quantile(.5):N3} ms   P95: {Quantile(.95):N3} ms";
                    if (sorted.Length < intervalCount) metrics += " (bounded sample)";
                }
                lines.Add(metrics);
            }
            return string.Join("\n", lines);
        }
    }

    private readonly Dictionary<IntPtr, MouseSample> samples = new();
    private readonly Stopwatch watch = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly ComboBox duration = new() { ItemsSource = new[] { 5, 10, 15 }, SelectedIndex = 1, Width = 90 };
    private readonly ComboBox devices = new() { DisplayMemberPath = nameof(MouseSample.Label), Margin = new Thickness(0, 5, 0, 8) };
    private readonly Button start = new() { Content = "Start capture", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 6, 8, 6), IsEnabled = false };
    private readonly Button stop = new() { Content = "Stop capture", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 6, 8, 6), IsEnabled = false };
    private readonly TextBlock captureStatus = new() { Text = "Preparing raw mouse input…", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock metrics = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Canvas chart = new() { Height = 180, ClipToBounds = true };
    private readonly TextBox distance = new() { Text = "10", MaxLength = 16, Width = 130 };
    private readonly TextBlock dpiEstimate = new() { TextWrapping = TextWrapping.Wrap };
    private HwndSource? source;
    private IntPtr buffer;
    private bool registered;
    private bool measuring;
    private int selectedSeconds;
    private int displayedDevices;

    public MouseDiagnosticsWindow(Window owner) : base(owner, "Mouse diagnostics",
        "Measure foreground raw input delivery, visualize relative counts and calculate sensitivity conversions.")
    {
        var measurement = Card("Raw input and report stability");
        Detail(measurement, "Keep this window active and move one mouse continuously on a flat surface for the capture duration.");
        Detail(measurement, "Arrival timing includes Windows message scheduling. It estimates delivered reports, not a programmed USB polling frequency or end-to-end latency.");
        var commands = new WrapPanel { Margin = new Thickness(0, 5, 0, 4) };
        commands.Children.Add(new TextBlock { Text = "Seconds", VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0) });
        commands.Children.Add(duration);
        commands.Children.Add(start);
        commands.Children.Add(stop);
        measurement.Children.Add(commands);
        measurement.Children.Add(captureStatus);
        measurement.Children.Add(devices);
        measurement.Children.Add(metrics);
        Detail(measurement, "Recent relative movement (auto scaled)");
        chart.Background = (Brush)owner.Resources["Surface"];
        measurement.Children.Add(chart);

        var calibration = Card("Approximate CPI/DPI measurement");
        Detail(calibration, "Capture a straight horizontal movement over a measured physical distance with no reversing. Let the timer finish while the mouse is still. The estimate uses net raw X counts and the distance you enter. Set your hardware DPI in its supported vendor software.");
        Detail(calibration, "Measured horizontal distance (cm)");
        calibration.Children.Add(distance);
        Action(calibration, "Estimate counts per inch", () =>
        {
            if (measuring) throw new InvalidOperationException("Stop the capture before estimating CPI.");
            if (devices.SelectedItem is not MouseSample sample || sample.Motion == 0 || sample.AbsoluteReports != 0)
                throw new InvalidOperationException("Capture a relative-motion mouse first.");
            double cm = Positive(distance.Text, "Physical distance");
            if (Math.Abs((double)sample.X) < 1) throw new InvalidOperationException("No net horizontal counts.");
            double estimatedDpi = Math.Abs((double)sample.X) * 2.54 / cm;
            double vertical = Math.Abs((double)sample.Y) / Math.Abs((double)sample.X);
            dpiEstimate.Text = $"Estimated {estimatedDpi:N0} counts/inch";
            if (vertical > 0.1) dpiEstimate.Text += " · Significant vertical movement; repeat along a straight line.";
            return System.Threading.Tasks.Task.CompletedTask;
        });
        calibration.Children.Add(dpiEstimate);

        var calculator = Card("Sensitivity conversion");
        Detail(calculator, "Enter the device DPI and the game's degrees-per-count coefficient at sensitivity 1. Values vary by game; use its documented or measured coefficient.");
        var sourceDpi = Field(calculator, "Source mouse DPI", "800");
        var sourceSensitivity = Field(calculator, "Source game sensitivity", "1");
        var sourceYaw = Field(calculator, "Source degrees/count at sensitivity 1", "0.022");
        var targetDpi = Field(calculator, "Target mouse DPI", "800");
        var targetYaw = Field(calculator, "Target degrees/count at sensitivity 1", "0.022");
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Action(calculator, "Calculate cm/360 and matching sensitivity", () =>
        {
            double dpi = Positive(sourceDpi.Text, "Source DPI");
            double sensitivity = Positive(sourceSensitivity.Text, "Source sensitivity");
            double yaw = Positive(sourceYaw.Text, "Source coefficient");
            double target = Positive(targetDpi.Text, "Target DPI");
            double coefficient = Positive(targetYaw.Text, "Target coefficient");
            double product = dpi * sensitivity * yaw;
            double cm = 360 * 2.54 / product;
            double converted = product / (target * coefficient);
            if (!double.IsFinite(cm) || !double.IsFinite(converted) || cm <= 0 || converted <= 0)
                throw new ArgumentOutOfRangeException(nameof(sensitivity), "Calculation exceeds the supported numeric range.");
            result.Text = $"Distance per full rotation: {cm:F3} cm\nMatching target sensitivity: {converted:G9}\nSource effective DPI: {dpi * sensitivity:G9}";
            return System.Threading.Tasks.Task.CompletedTask;
        });
        calculator.Children.Add(result);
        Detail(calculator, "The converter assumes linear count-to-angle input. Game-specific acceleration, scoped multipliers, FOV-dependent behavior and non-linear sensitivity scales require direct calibration.");

        start.Click += (_, _) => Begin();
        stop.Click += (_, _) => End("Capture stopped.");
        devices.SelectionChanged += (_, _) => RefreshDisplay();
        chart.SizeChanged += (_, _) => Draw();
        timer.Tick += (_, _) => Tick();
        SourceInitialized += (_, _) => Register();
        Deactivated += (_, _) => { if (measuring) End("Capture ended when this window lost focus."); };
        Closed += (_, _) => Release();
    }

    private static TextBox Field(Panel parent, string label, string value)
    {
        Detail(parent, label);
        var box = new TextBox { Text = value, Width = 150, MaxLength = 24,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        parent.Children.Add(box);
        return box;
    }

    private static double Positive(string text, string label)
    {
        if ((!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double number) &&
            !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) ||
            !double.IsFinite(number) || number <= 0 || number > 1e12)
            throw new ArgumentException(label + " must be a positive finite number.");
        return number;
    }

    private void Register()
    {
        var handle = new WindowInteropHelper(this).Handle;
        source = HwndSource.FromHwnd(handle);
        if (source is null)
        {
            captureStatus.Text = "Raw input unavailable for this window.";
            return;
        }
        buffer = Marshal.AllocHGlobal(BufferCapacity);
        var device = new RawInputDevice { UsagePage = 1, Usage = 2, Flags = 0, Target = handle };
        registered = RegisterRawInputDevices([device], 1, (uint)Marshal.SizeOf<RawInputDevice>());
        if (!registered)
        {
            captureStatus.Text = new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
            Marshal.FreeHGlobal(buffer);
            buffer = IntPtr.Zero;
            return;
        }
        source.AddHook(InputHook);
        captureStatus.Text = "Ready. No input is recorded until you start a capture.";
        start.IsEnabled = true;
    }

    private void Release()
    {
        timer.Stop();
        if (registered)
        {
            source?.RemoveHook(InputHook);
            var device = new RawInputDevice { UsagePage = 1, Usage = 2, Flags = RidevRemove, Target = IntPtr.Zero };
            _ = RegisterRawInputDevices([device], 1, (uint)Marshal.SizeOf<RawInputDevice>());
            registered = false;
        }
        if (buffer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(buffer);
            buffer = IntPtr.Zero;
        }
    }

    private IntPtr InputHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // WPF's default window handling remains active for the cleanup of WM_INPUT.
        if (message != WmInput || !measuring || !IsActive || buffer == IntPtr.Zero) return IntPtr.Zero;
        long tick = Stopwatch.GetTimestamp();
        uint size = BufferCapacity;
        uint read = GetRawInputData(lParam, RidInput, buffer, ref size, HeaderSize);
        if (read == uint.MaxValue || read < HeaderSize + MouseSize || read > BufferCapacity) return IntPtr.Zero;
        var header = Marshal.PtrToStructure<RawInputHeader>(buffer);
        if (header.Type != 0 || header.Size < HeaderSize + MouseSize) return IntPtr.Zero;
        var mouse = Marshal.PtrToStructure<RawMouse>(IntPtr.Add(buffer, (int)HeaderSize));
        if (!samples.TryGetValue(header.Device, out var sample))
        {
            if (samples.Count >= 16) return IntPtr.Zero;
            sample = new MouseSample(DeviceLabel(header.Device, samples.Count + 1));
            samples.Add(header.Device, sample);
        }
        sample.Receive(mouse, tick);
        return IntPtr.Zero;
    }

    private static string DeviceLabel(IntPtr device, int index)
    {
        if (device == IntPtr.Zero) return "Mouse stream (unidentified)";
        string label = $"Mouse {index}";
        uint size = 0;
        uint response = GetRawInputDeviceInfo(device, RidiDeviceName, null, ref size);
        if (response == uint.MaxValue || size == 0 || size > 4096) return label;
        var name = new StringBuilder((int)size + 1);
        if (GetRawInputDeviceInfo(device, RidiDeviceName, name, ref size) == uint.MaxValue) return label;
        var match = Regex.Match(name.ToString(), "VID_([0-9A-F]{4})&PID_([0-9A-F]{4})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        return match.Success ? $"{label} · VID {match.Groups[1].Value} / PID {match.Groups[2].Value}" : label;
    }

    private void Begin()
    {
        if (!registered || measuring) return;
        samples.Clear();
        displayedDevices = 0;
        devices.ItemsSource = null;
        dpiEstimate.Text = "";
        metrics.Text = "Waiting for relative mouse input…";
        selectedSeconds = duration.SelectedItem is int seconds ? seconds : 10;
        measuring = true;
        start.IsEnabled = duration.IsEnabled = false;
        stop.IsEnabled = true;
        watch.Restart();
        timer.Start();
        captureStatus.Text = $"Capturing for {selectedSeconds} seconds…";
        Draw();
    }

    private void Tick()
    {
        if (watch.Elapsed.TotalSeconds >= selectedSeconds)
        {
            End("Capture finished.");
            return;
        }
        captureStatus.Text = $"Capturing… {Math.Max(0, selectedSeconds - watch.Elapsed.TotalSeconds):F1} seconds remaining";
        RefreshDisplay();
    }

    private void End(string message)
    {
        if (!measuring) return;
        measuring = false;
        timer.Stop();
        watch.Stop();
        start.IsEnabled = registered;
        duration.IsEnabled = true;
        stop.IsEnabled = false;
        captureStatus.Text = message + $" Duration: {watch.Elapsed.TotalSeconds:F1} seconds.";
        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        if (displayedDevices != samples.Count)
        {
            var old = devices.SelectedItem as MouseSample;
            displayedDevices = samples.Count;
            devices.ItemsSource = samples.Values.ToArray();
            devices.SelectedItem = old ?? samples.Values.FirstOrDefault();
        }
        if (devices.SelectedItem is MouseSample sample)
            metrics.Text = sample.Summary(!measuring);
        else if (!measuring) metrics.Text = "No raw mouse reports captured.";
        Draw();
    }

    private void Draw()
    {
        chart.Children.Clear();
        if (devices.SelectedItem is not MouseSample sample || sample.Recent.Count < 2 ||
            chart.ActualWidth <= 20 || chart.ActualHeight <= 20) return;
        var points = sample.Recent.ToArray();
        var left = points.Min(p => p.X);
        var right = points.Max(p => p.X);
        var top = points.Min(p => p.Y);
        var bottom = points.Max(p => p.Y);
        double scale = Math.Min((chart.ActualWidth - 20) / Math.Max(1, right - left),
            (chart.ActualHeight - 20) / Math.Max(1, bottom - top));
        double x = chart.ActualWidth / 2 - (left + right) / 2 * scale;
        double y = chart.ActualHeight / 2 - (top + bottom) / 2 * scale;
        var trace = new Polyline { Stroke = (Brush)Owner.Resources["Ink"], StrokeThickness = 1.5 };
        foreach (var point in points) trace.Points.Add(new Point(x + point.X * scale, y + point.Y * scale));
        chart.Children.Add(trace);
    }
}
