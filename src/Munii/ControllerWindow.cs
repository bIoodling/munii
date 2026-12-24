using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Munii;

internal sealed class ControllerWindow : Window
{
    private sealed record Diagnostic(string Mode, Stopwatch Time)
    {
        public int Samples;
        public double LeftPeak, RightPeak;
        public byte LeftTriggerMin = 255, RightTriggerMin = 255, LeftTriggerMax, RightTriggerMax;
        public short LeftXMin = short.MaxValue, LeftYMin = short.MaxValue, RightXMin = short.MaxValue, RightYMin = short.MaxValue;
        public short LeftXMax = short.MinValue, LeftYMax = short.MinValue, RightXMax = short.MinValue, RightYMax = short.MinValue;
        public void Sample(ControllerMonitor.State state)
        {
            Samples++;
            LeftPeak = Math.Max(LeftPeak, Magnitude(state.LeftX, state.LeftY));
            RightPeak = Math.Max(RightPeak, Magnitude(state.RightX, state.RightY));
            LeftXMin = Math.Min(LeftXMin, state.LeftX); LeftXMax = Math.Max(LeftXMax, state.LeftX);
            LeftYMin = Math.Min(LeftYMin, state.LeftY); LeftYMax = Math.Max(LeftYMax, state.LeftY);
            RightXMin = Math.Min(RightXMin, state.RightX); RightXMax = Math.Max(RightXMax, state.RightX);
            RightYMin = Math.Min(RightYMin, state.RightY); RightYMax = Math.Max(RightYMax, state.RightY);
            LeftTriggerMin = Math.Min(LeftTriggerMin, state.LeftTrigger); LeftTriggerMax = Math.Max(LeftTriggerMax, state.LeftTrigger);
            RightTriggerMin = Math.Min(RightTriggerMin, state.RightTrigger); RightTriggerMax = Math.Max(RightTriggerMax, state.RightTrigger);
        }
    }

    private readonly ComboBox slot = new() { MinWidth = 180 };
    private readonly TextBlock status = new() { FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock values = new() { FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock buttons = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock note = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock diagnostics = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock packetRate = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox stored = new();
    private readonly TextBox name = new();
    private readonly ComboBox mappingSource = new(), mappingTarget = new();
    private readonly ControllerModelView model = new();
    private readonly TabControl tabs = new();
    private readonly TabItem sticksTab = new() { Header = "Sticks" };
    private readonly TabItem triggerTab = new() { Header = "Triggers" };
    private readonly TabItem mappingTab = new() { Header = "Mapping" };
    private readonly TabItem desktopTab = new() { Header = "Desktop" };
    private readonly TabItem hidTab = new() { Header = "HID" };
    private readonly ComboBox hidDevices = new();
    private readonly ContentControl hidModelHost = new();
    private readonly TextBlock hidLayoutLabel = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock hidSelectedPart = new() { TextWrapping = TextWrapping.Wrap };
    private ControllerModelView? hidModel;
    private IntPtr hidModelHandle;
    private readonly TextBlock hidTelemetry = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Stopwatch hidRateClock = Stopwatch.StartNew();
    private RawControllerReader? rawReader;
    private long lastHidUpdate, previousHidReports;
    private double hidRate;
    private readonly DesktopControllerSession desktop = new();
    private TextBlock? desktopStatus;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch time = Stopwatch.StartNew();
    private readonly Stopwatch rateWindow = Stopwatch.StartNew();
    private readonly Brush ink, muted, line, panel;
    private ControllerProfile profile = new();
    private ControllerCurveView? leftCurve, rightCurve;
    private long lastInfo = -1000;
    private uint? previousPacket;
    private int packetChanges, snapshots;
    private ControllerMonitor.DeviceInfo? info;
    private Diagnostic? measurement;
    private uint? vibrationSlot;
    private long vibrationGeneration;
    private bool changingMapping;

    public ControllerWindow(Window owner)
    {
        Owner = owner;
        Title = "Controller";
        Width = 1100;
        Height = 760;
        MinWidth = 900;
        MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = ink = (Brush)owner.Resources["Ink"];
        muted = (Brush)owner.Resources["Muted"];
        line = (Brush)owner.Resources["Line"];
        panel = (Brush)owner.Resources["Panel"];
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        var root = new DockPanel { Margin = new Thickness(24) };
        var header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = new StackPanel();
        heading.Children.Add(Label("Controller studio", 27, true));
        heading.Children.Add(Label("Configure profiles, visualise input and diagnose XInput-compatible controllers", 13));
        header.Children.Add(heading);
        slot.Margin = new Thickness(12, 6, 0, 6);
        slot.VerticalAlignment = VerticalAlignment.Center;
        for (int i = 0; i < 4; i++) slot.Items.Add($"Controller slot {i + 1}");
        slot.SelectedIndex = 0;
        System.Windows.Automation.AutomationProperties.SetName(slot, "Controller slot");
        Grid.SetColumn(slot, 1);
        header.Children.Add(slot);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        note.Foreground = muted;
        note.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(note, Dock.Bottom);
        root.Children.Add(note);
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var live = new StackPanel();
        live.Children.Add(Label("Generic XInput gamepad", 19, true));
        live.Children.Add(status);
        live.Children.Add(model);
        live.Children.Add(Label("Drag to orbit · scroll to zoom · click a control", 12));
        var viewActions = new WrapPanel();
        viewActions.Children.Add(Action("Front view", model.Front));
        viewActions.Children.Add(Action("Rear view", model.Rear));
        live.Children.Add(viewActions);
        live.Children.Add(Label("Live profile output", 17, true));
        live.Children.Add(values);
        live.Children.Add(buttons);
        live.Children.Add(packetRate);
        var visualCard = new Border { Child = new ScrollViewer { Content = live, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Background = panel, BorderBrush = line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(15), Margin = new Thickness(0, 0, 12, 0) };
        columns.Children.Add(visualCard);

        tabs.Background = panel;
        tabs.BorderBrush = line;
        tabs.Items.Add(sticksTab);
        tabs.Items.Add(triggerTab);
        tabs.Items.Add(mappingTab);
        tabs.Items.Add(desktopTab);
        var diagnosticsTab = new TabItem { Header = "Diagnostics" };
        diagnosticsTab.Content = BuildDiagnostics();
        tabs.Items.Add(diagnosticsTab);
        hidTab.Content = BuildHidPanel();
        tabs.Items.Add(hidTab);
        tabs.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, tabs) && tabs.SelectedItem == hidTab) LoadHidModel(); };
        var profileTab = new TabItem { Header = "Profiles" };
        profileTab.Content = BuildProfiles();
        tabs.Items.Add(profileTab);
        Grid.SetColumn(tabs, 1);
        columns.Children.Add(tabs);
        root.Children.Add(columns);
        Content = root;

        try { RefreshSaved(); if (stored.Items.Contains("Default")) profile = ControllerProfiles.Load("Default"); }
        catch (Exception e) { note.Text = "Saved default could not be loaded: " + e.Message; }
        BuildEditors();
        if (string.IsNullOrWhiteSpace(note.Text))
            note.Text = "Profile mappings and curves transform the live preview. The optional Desktop component outputs configured keyboard keys only in supported desktop apps. Onboard profile writing and gamepad-to-gamepad output need a supported device interface.";
        model.PartSelected += SelectPart;
        slot.SelectionChanged += (_, _) => ResetConnection();
        SourceInitialized += (_, _) => OpenRawControllerReader();
        timer.Tick += (_, _) => Update();
        Loaded += (_, _) => { Update(); timer.Start(); };
        Closing += (_, _) =>
        {
            try { rawReader?.Dispose(); }
            catch (Exception e) { note.Text = e.Message; }
            rawReader = null;
        };
        Closed += (_, _) =>
        {
            timer.Stop();
            StopVibration();
            desktop.Dispose();
        };
    }

    private TextBlock Label(string text, double size = 13, bool bold = false) =>
        new() { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 5) };

    private Button Action(string text, System.Action run)
    {
        var result = new Button { Content = text, Foreground = ink, Background = panel, BorderBrush = line,
            Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 5, 6, 5) };
        result.Click += (_, _) =>
        {
            try { run(); }
            catch (Exception e) { note.Text = e.Message; }
        };
        return result;
    }

    private StackPanel EditorPanel() => new() { Margin = new Thickness(14) };
    private ScrollViewer Scroll(Panel contents) => new() { Content = contents, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private Slider Parameter(StackPanel contents, string title, double min, double max, double current, Action<double> apply)
    {
        var label = Label($"{title}  {current:0.00}");
        var slider = new Slider { Minimum = min, Maximum = max, Value = current,
            SmallChange = .01, LargeChange = .05, TickFrequency = .01, Margin = new Thickness(0, 0, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(slider, title);
        contents.Children.Add(label);
        contents.Children.Add(slider);
        slider.ValueChanged += (_, e) => { apply(e.NewValue); label.Text = $"{title}  {e.NewValue:0.00}"; };
        return slider;
    }

    private void Toggle(StackPanel contents, string title, bool current, Action<bool> apply)
    {
        var check = new CheckBox { Content = title, IsChecked = current, Foreground = ink, Margin = new Thickness(0, 3, 0, 3) };
        check.Checked += (_, _) => apply(true);
        check.Unchecked += (_, _) => apply(false);
        contents.Children.Add(check);
    }

    private void BuildEditors()
    {
        name.Text = profile.Name;
        var stickGrid = EditorPanel();
        leftCurve = StickEditor(stickGrid, "Left stick", profile.Left);
        rightCurve = StickEditor(stickGrid, "Right stick", profile.Right);
        sticksTab.Content = Scroll(stickGrid);
        var triggerGrid = EditorPanel();
        TriggerEditor(triggerGrid, "Left trigger", profile.LeftTrigger);
        TriggerEditor(triggerGrid, "Right trigger", profile.RightTrigger);
        triggerGrid.Children.Add(Label("Vibration test intensities", 17, true));
        Parameter(triggerGrid, "Low-frequency motor", 0, 1, profile.VibrationLow, v => profile.VibrationLow = v);
        Parameter(triggerGrid, "High-frequency motor", 0, 1, profile.VibrationHigh, v => profile.VibrationHigh = v);
        var test = Action("Test vibration for 0.6 seconds", () => { _ = TestVibration(); });
        triggerGrid.Children.Add(test);
        triggerTab.Content = Scroll(triggerGrid);
        if (mappingTab.Content is null) mappingTab.Content = BuildMapping();
        PopulateMappingTarget();
        desktopTab.Content = BuildDesktop();
    }

    private ControllerCurveView StickEditor(StackPanel contents, string title, StickProfile stick)
    {
        contents.Children.Add(Label(title, 19, true));
        var preset = new ComboBox { ItemsSource = StickProfile.Presets, SelectedItem = "Custom", Margin = new Thickness(0, 0, 0, 6) };
        if (stick.Points.SequenceEqual(StickProfile.Preset("Linear"))) preset.SelectedItem = "Linear";
        var curve = new ControllerCurveView(stick, ink, line);
        preset.SelectionChanged += (_, _) =>
        {
            if (preset.SelectedItem is string value && value != "Custom")
            {
                stick.Points = StickProfile.Preset(value);
                curve.InvalidateVisual();
            }
        };
        curve.Edited += () => preset.SelectedItem = "Custom";
        contents.Children.Add(preset);
        contents.Children.Add(curve);
        contents.Children.Add(Label("Drag a point or select it with 1–3 and move with arrow keys. Blue marker shows live input.", 12));
        var inner = Parameter(contents, title + " inner deadzone", 0, Math.Min(.95, stick.Outer - .0100001), stick.Inner, v => stick.Inner = v);
        var outer = Parameter(contents, title + " outer limit", stick.Inner + .0100001, 1, stick.Outer, v => stick.Outer = v);
        inner.ValueChanged += (_, _) => outer.Minimum = inner.Value + .0100001;
        outer.ValueChanged += (_, _) => inner.Maximum = Math.Min(.95, outer.Value - .0100001);
        Parameter(contents, title + " anti-deadzone", 0, .95, stick.Anti, v => stick.Anti = v);
        Parameter(contents, title + " X sensitivity", .1, 3, stick.SensitivityX, v => stick.SensitivityX = v);
        Parameter(contents, title + " Y sensitivity", .1, 3, stick.SensitivityY, v => stick.SensitivityY = v);
        Toggle(contents, "Axial deadzone (otherwise circular radial)", stick.Axial, v => stick.Axial = v);
        Toggle(contents, "Invert X", stick.InvertX, v => stick.InvertX = v);
        Toggle(contents, "Invert Y", stick.InvertY, v => stick.InvertY = v);
        contents.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 8) });
        return curve;
    }

    private void TriggerEditor(StackPanel contents, string title, TriggerProfile trigger)
    {
        contents.Children.Add(Label(title, 19, true));
        var inner = Parameter(contents, title + " inner deadzone", 0, Math.Min(.95, trigger.Outer - .0100001), trigger.Inner, v => trigger.Inner = v);
        var outer = Parameter(contents, title + " outer limit", trigger.Inner + .0100001, 1, trigger.Outer, v => trigger.Outer = v);
        inner.ValueChanged += (_, _) => outer.Minimum = inner.Value + .0100001;
        outer.ValueChanged += (_, _) => inner.Maximum = Math.Min(.95, outer.Value - .0100001);
        Parameter(contents, title + " sensitivity", .1, 3, trigger.Sensitivity, v => trigger.Sensitivity = v);
        Parameter(contents, title + " activation threshold", 0, 1, trigger.Activation, v => trigger.Activation = v);
        contents.Children.Add(new Separator { Margin = new Thickness(0, 8, 0, 8) });
    }

    private ScrollViewer BuildMapping()
    {
        var contents = EditorPanel();
        contents.Children.Add(Label("Button mapping", 19, true));
        contents.Children.Add(Label("Select a physical button and choose its logical output in the profile preview. Disabled suppresses that output."));
        var source = Enum.GetValues<ControllerMonitor.Buttons>();
        mappingSource.ItemsSource = source;
        mappingTarget.ItemsSource = new[] { "Disabled" }.Concat(source.Select(b => b.ToString())).ToArray();
        contents.Children.Add(Label("Physical input"));
        contents.Children.Add(mappingSource);
        contents.Children.Add(Label("Logical output"));
        contents.Children.Add(mappingTarget);
        System.Windows.Automation.AutomationProperties.SetName(mappingSource, "Physical button");
        System.Windows.Automation.AutomationProperties.SetName(mappingTarget, "Logical button");
        mappingSource.SelectionChanged += (_, _) => PopulateMappingTarget();
        mappingTarget.SelectionChanged += (_, _) =>
        {
            if (changingMapping || mappingSource.SelectedItem is not ControllerMonitor.Buttons input ||
                mappingTarget.SelectedItem is not string output) return;
            var mapped = output == "Disabled" ? 0 : Enum.Parse<ControllerMonitor.Buttons>(output);
            if (mapped == input) profile.Mapping.Remove(input); else profile.Mapping[input] = mapped;
        };
        mappingSource.SelectedIndex = 0;
        contents.Children.Add(Action("Reset all button mappings", () => { profile.Mapping.Clear(); PopulateMappingTarget(); }));
        return Scroll(contents);
    }

    private void PopulateMappingTarget()
    {
        if (mappingSource.SelectedItem is not ControllerMonitor.Buttons input) return;
        var output = profile.Mapping.TryGetValue(input, out var selected) ? selected : input;
        changingMapping = true;
        mappingTarget.SelectedItem = output == 0 ? "Disabled" : output.ToString();
        changingMapping = false;
    }

    private ScrollViewer BuildDesktop()
    {
        var contents = EditorPanel();
        contents.Children.Add(Label("Optional desktop keyboard output", 19, true));
        contents.Children.Add(Label("Choose a supported foreground application and define one-to-one key bindings. Start launches a separate visible component with the current profile snapshot. Stop or close this studio to end it."));
        var app = new ComboBox { ItemsSource = Enum.GetValues<DesktopApp>(), SelectedItem = profile.DesktopTarget };
        app.SelectionChanged += (_, _) => { if (app.SelectedItem is DesktopApp target) profile.DesktopTarget = target; };
        contents.Children.Add(Label("Supported target application"));
        contents.Children.Add(app);
        desktopStatus = Label(desktop.Status());
        var actions = new WrapPanel();
        actions.Children.Add(Action("Start desktop output", () =>
        {
            if (slot.SelectedIndex < 0 || info is null) throw new InvalidOperationException("Connect a controller and select its slot.");
            profile.Name = name.Text;
            if (MessageBox.Show(this,
                $"Enable one-to-one keyboard output in {profile.DesktopTarget}?\n\nInput is sent only when that supported Windows desktop application has focus. Physical controller input remains visible to Windows. Stop or close Controller studio to end the component.",
                "Start optional component", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            desktop.Start((uint)slot.SelectedIndex, profile);
            if (desktopStatus is not null) desktopStatus.Text = desktop.Status();
        }));
        actions.Children.Add(Action("Stop desktop output", () =>
        {
            desktop.Stop();
            if (desktopStatus is not null) desktopStatus.Text = desktop.Status();
        }));
        contents.Children.Add(actions);
        contents.Children.Add(desktopStatus);
        contents.Children.Add(Label("Edits made while running take effect after restarting the component. No startup service is installed."));
        contents.Children.Add(Label("Logical button to keyboard", 17, true));
        var keys = Enum.GetValues<DesktopKey>();
        foreach (var button in Enum.GetValues<ControllerMonitor.Buttons>())
        {
            contents.Children.Add(Label(button.ToString()));
            var selected = profile.DesktopBindings.TryGetValue(button, out var binding) ? binding : DesktopKey.Disabled;
            var combo = new ComboBox { ItemsSource = keys, SelectedItem = selected };
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is not DesktopKey key) return;
                if (key == DesktopKey.Disabled) profile.DesktopBindings.Remove(button);
                else profile.DesktopBindings[button] = key;
            };
            contents.Children.Add(combo);
        }
        contents.Children.Add(Label("Stick directions", 17, true));
        var left = new ComboBox { ItemsSource = Enum.GetValues<DesktopStickMode>(), SelectedItem = profile.DesktopLeftStick };
        left.SelectionChanged += (_, _) => { if (left.SelectedItem is DesktopStickMode mode) profile.DesktopLeftStick = mode; };
        contents.Children.Add(Label("Left stick mode"));
        contents.Children.Add(left);
        var right = new ComboBox { ItemsSource = Enum.GetValues<DesktopStickMode>(), SelectedItem = profile.DesktopRightStick };
        right.SelectionChanged += (_, _) => { if (right.SelectedItem is DesktopStickMode mode) profile.DesktopRightStick = mode; };
        contents.Children.Add(Label("Right stick mode"));
        contents.Children.Add(right);
        Parameter(contents, "Stick activation threshold", .15, 1, profile.DesktopStickThreshold, v => profile.DesktopStickThreshold = v);
        var lt = new ComboBox { ItemsSource = keys, SelectedItem = profile.DesktopLeftTrigger };
        lt.SelectionChanged += (_, _) => { if (lt.SelectedItem is DesktopKey key) profile.DesktopLeftTrigger = key; };
        contents.Children.Add(Label("Left trigger key"));
        contents.Children.Add(lt);
        var rt = new ComboBox { ItemsSource = keys, SelectedItem = profile.DesktopRightTrigger };
        rt.SelectionChanged += (_, _) => { if (rt.SelectedItem is DesktopKey key) profile.DesktopRightTrigger = key; };
        contents.Children.Add(Label("Right trigger key"));
        contents.Children.Add(rt);
        return Scroll(contents);
    }

    private ScrollViewer BuildHidPanel()
    {
        var contents = EditorPanel();
        contents.Children.Add(Label("Raw HID controllers", 19, true));
        contents.Children.Add(Label("Windows identifies raw joystick/gamepad collections by vendor and product. This inventory is independent of XInput slots, which do not expose these hardware identifiers."));
        contents.Children.Add(hidDevices);
        System.Windows.Automation.AutomationProperties.SetName(hidDevices, "Raw HID controller");
        contents.Children.Add(Action("Refresh HID inventory", RefreshRawDevices));
        contents.Children.Add(Label("Foreground report telemetry", 17, true));
        contents.Children.Add(Label("Move controls while Controller studio has focus. HID usage values are raw descriptor-defined counts. Button usage numbers do not imply the XInput button layout."));
        hidTelemetry.Foreground = ink;
        contents.Children.Add(hidTelemetry);
        contents.Children.Add(Label("Detected controller layout", 17, true));
        hidLayoutLabel.Foreground = ink;
        hidSelectedPart.Foreground = ink;
        contents.Children.Add(hidLayoutLabel);
        contents.Children.Add(hidModelHost);
        var views = new WrapPanel();
        views.Children.Add(Action("Front view", () => hidModel?.Front()));
        views.Children.Add(Action("Rear view", () => hidModel?.Rear()));
        contents.Children.Add(views);
        contents.Children.Add(hidSelectedPart);
        hidDevices.SelectionChanged += (_, _) =>
        {
            rawReader?.Select(hidDevices.SelectedItem as RawControllerDevice);
            previousHidReports = 0;
            hidRate = 0;
            hidRateClock.Restart();
            hidTelemetry.Text = "Waiting for input reports.";
            if (tabs.SelectedItem == hidTab) LoadHidModel();
        };
        return Scroll(contents);
    }

    private void LoadHidModel()
    {
        var device = hidDevices.SelectedItem as RawControllerDevice;
        if (device is null)
        {
            hidModelHost.Content = hidModel = null;
            hidModelHandle = IntPtr.Zero;
            hidLayoutLabel.Text = "Select an exposed HID controller.";
            hidSelectedPart.Text = "";
            return;
        }
        if (hidModel is not null && hidModelHandle == device.Handle) return;
        var style = device.Model switch
        {
            "Xbox Elite" => ControllerModelStyle.Elite,
            "Xbox Elite Series 2" => ControllerModelStyle.Elite2,
            "DualShock 4" => ControllerModelStyle.DualShock4,
            "DualSense" => ControllerModelStyle.DualSense,
            "DualSense Edge" => ControllerModelStyle.DualSenseEdge,
            "Nintendo Switch Pro" => ControllerModelStyle.SwitchPro,
            _ => ControllerModelStyle.Generic
        };
        hidLayoutLabel.Text = $"{device.Model}: procedural layout illustration based on the reported USB identifiers. Raw usage telemetry above is independent of this illustration; native per-control mapping is model-dependent.";
        hidSelectedPart.Text = "Drag to orbit · scroll to zoom · click a visible control";
        hidModelHandle = device.Handle;
        hidModel = new ControllerModelView(style);
        hidModel.PartSelected += part => hidSelectedPart.Text = "Illustrated control: " + part;
        hidModelHost.Content = hidModel;
    }

    private void OpenRawControllerReader()
    {
        try
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            if (source is null) throw new InvalidOperationException("Controller window handle is unavailable.");
            rawReader = new RawControllerReader(source);
            rawReader.DevicesChanged += RefreshRawDevices;
            RefreshRawDevices();
        }
        catch (Exception e) { hidTelemetry.Text = "Raw HID input unavailable: " + e.Message; }
    }

    private void RefreshRawDevices()
    {
        try
        {
            var selected = hidDevices.SelectedItem as RawControllerDevice;
            var devices = RawControllerReader.Devices();
            hidDevices.ItemsSource = devices;
            hidDevices.SelectedItem = devices.FirstOrDefault(d => d.Handle == selected?.Handle) ?? devices.FirstOrDefault();
            if (devices.Count == 0) hidTelemetry.Text = "No raw gamepad or joystick collection is currently exposed.";
        }
        catch (Exception e) { hidTelemetry.Text = e.Message; }
    }

    private void UpdateRawTelemetry()
    {
        if (rawReader is null || hidDevices.SelectedItem is not RawControllerDevice || time.ElapsedMilliseconds - lastHidUpdate < 100) return;
        lastHidUpdate = time.ElapsedMilliseconds;
        var telemetry = rawReader.Telemetry();
        if (telemetry is null)
        {
            hidTelemetry.Text = rawReader.Error ?? "Waiting for foreground HID input reports.";
            return;
        }
        if (hidRateClock.Elapsed.TotalSeconds >= 1)
        {
            hidRate = Math.Max(0, telemetry.Reports - previousHidReports) / hidRateClock.Elapsed.TotalSeconds;
            previousHidReports = telemetry.Reports;
            hidRateClock.Restart();
        }
        hidTelemetry.Text =
            $"Delivered reports: {telemetry.Reports:N0} · {hidRate:0.0}/s observed\n" +
            $"Report size: {telemetry.ReportBytes} bytes · Prefix: {telemetry.Prefix}\n" +
            $"Button usages: {telemetry.Buttons}\nAxes: {telemetry.Axes}" +
            (rawReader.Error is string error ? "\n" + error : "");
    }

    private ScrollViewer BuildDiagnostics()
    {
        var contents = EditorPanel();
        contents.Children.Add(Label("Input diagnostics", 19, true));
        contents.Children.Add(Label("The displayed sample/change rate is observed by this application's UI polling and is not the hardware report rate or physical latency."));
        contents.Children.Add(Action("Capture resting stick drift (4 seconds)", () => BeginDiagnostic("Drift")));
        contents.Children.Add(Action("Capture full stick/trigger range (8 seconds)", () => BeginDiagnostic("Range")));
        contents.Children.Add(Action("Clear result", () => { measurement = null; diagnostics.Text = ""; }));
        contents.Children.Add(diagnostics);
        contents.Children.Add(Label("Battery and connection data are reported by the Windows XInput driver. The HID tab lists independently detected raw controller collections and observed report telemetry."));
        return Scroll(contents);
    }

    private ScrollViewer BuildProfiles()
    {
        var contents = EditorPanel();
        contents.Children.Add(Label("Profiles", 19, true));
        contents.Children.Add(Label("Profile name"));
        contents.Children.Add(name);
        contents.Children.Add(Action("Save local profile", () =>
        {
            profile.Name = name.Text;
            if (ControllerProfiles.Names().Contains(profile.Name, StringComparer.OrdinalIgnoreCase) &&
                MessageBox.Show(this, "Replace the saved profile with the current configuration?", "Save profile",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            ControllerProfiles.Save(profile);
            RefreshSaved();
            stored.SelectedItem = profile.Name;
            note.Text = $"Saved profile {profile.Name}";
        }));
        contents.Children.Add(Label("Saved profiles"));
        contents.Children.Add(stored);
        contents.Children.Add(Action("Load selected profile", () =>
        {
            if (stored.SelectedItem is not string selection) return;
            ReplaceProfile(ControllerProfiles.Load(selection));
        }));
        contents.Children.Add(Action("New default profile", () => ReplaceProfile(new ControllerProfile { Name = "New profile" })));
        contents.Children.Add(Action("Import JSON", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Controller profile|*.json" };
            if (dialog.ShowDialog(this) == true) ReplaceProfile(ControllerProfiles.Read(dialog.FileName));
        }));
        contents.Children.Add(Action("Export JSON", () =>
        {
            profile.Name = name.Text;
            profile.Validate();
            var dialog = new SaveFileDialog { Filter = "Controller profile|*.json", FileName = profile.Name + ".json" };
            if (dialog.ShowDialog(this) == true) ControllerProfiles.Write(profile, dialog.FileName);
        }));
        contents.Children.Add(Label("Profiles are stored locally. Export or import to transfer them between installations."));
        return Scroll(contents);
    }

    private void RefreshSaved()
    {
        stored.ItemsSource = ControllerProfiles.Names();
        stored.SelectedIndex = stored.Items.Count > 0 ? 0 : -1;
    }

    private void ReplaceProfile(ControllerProfile next)
    {
        next.Validate();
        desktop.Stop();
        profile = next;
        BuildEditors();
        note.Text = $"Loaded {profile.Name} for live preview.";
    }

    private void SelectPart(string part)
    {
        if (part.Contains("trigger", StringComparison.OrdinalIgnoreCase)) tabs.SelectedItem = triggerTab;
        else
        {
            string token = part.Replace("D-pad", "DPad", StringComparison.OrdinalIgnoreCase).Replace(" ", "");
            if (Enum.TryParse<ControllerMonitor.Buttons>(token, true, out var button) && Enum.IsDefined(button))
            {
                tabs.SelectedItem = mappingTab;
                mappingSource.SelectedItem = button;
            }
            else if (part.Contains("stick", StringComparison.OrdinalIgnoreCase)) tabs.SelectedItem = sticksTab;
        }
        note.Text = "Selected control: " + part;
    }

    private void ResetConnection()
    {
        StopVibration();
        desktop.Stop();
        info = null;
        previousPacket = null;
        packetChanges = snapshots = 0;
        rateWindow.Restart();
        lastInfo = -1000;
        if (measurement is not null)
        {
            measurement = null;
            diagnostics.Text = "Capture stopped because the selected slot changed.";
        }
    }

    private async Task TestVibration()
    {
        if (vibrationSlot is not null) return;
        if (slot.SelectedIndex < 0 || info?.HasVibration != true)
        {
            note.Text = "The selected controller does not report vibration support.";
            return;
        }
        uint index = (uint)slot.SelectedIndex;
        long generation = ++vibrationGeneration;
        try
        {
            vibrationSlot = index;
            ControllerMonitor.Vibrate(index, profile.VibrationLow, profile.VibrationHigh);
            await Task.Delay(600);
        }
        catch (Exception e) { note.Text = e.Message; }
        finally
        {
            if (vibrationGeneration == generation && vibrationSlot == index) StopVibration();
        }
    }

    private void StopVibration()
    {
        if (vibrationSlot is not uint index) return;
        vibrationSlot = null;
        vibrationGeneration++;
        try { ControllerMonitor.Vibrate(index, 0, 0); }
        catch (Exception e) { note.Text = "Vibration stop: " + e.Message; }
    }

    private void BeginDiagnostic(string mode)
    {
        if (slot.SelectedIndex < 0 || info is null)
        {
            diagnostics.Text = "Connect a controller first.";
            return;
        }
        measurement = new Diagnostic(mode, Stopwatch.StartNew());
        diagnostics.Text = mode == "Drift" ? "Leave both sticks centred and untouched." :
            "Sweep both sticks through their full range and fully press and release the triggers.";
    }

    private static double Magnitude(short x, short y)
    {
        double nx = x / (x < 0 ? 32768d : 32767d);
        double ny = y / (y < 0 ? 32768d : 32767d);
        return Math.Sqrt(nx * nx + ny * ny);
    }

    private void Capture(ControllerMonitor.State state)
    {
        if (measurement is not { } capture) return;
        capture.Sample(state);
        int seconds = capture.Mode == "Drift" ? 4 : 8;
        if (capture.Time.Elapsed.TotalSeconds < seconds)
        {
            diagnostics.Text = $"{capture.Mode} capture · {seconds - capture.Time.Elapsed.TotalSeconds:0.0} seconds left.";
            return;
        }
        diagnostics.Text = capture.Mode == "Drift"
            ? $"Observed peak resting deflection · left {capture.LeftPeak:P1} · right {capture.RightPeak:P1} ({capture.Samples} samples)."
            : $"Observed axis counts ({capture.Samples} samples)\nLeft X: {capture.LeftXMin} to {capture.LeftXMax} · Y: {capture.LeftYMin} to {capture.LeftYMax}\n" +
              $"Right X: {capture.RightXMin} to {capture.RightXMax} · Y: {capture.RightYMin} to {capture.RightYMax}\n" +
              $"Triggers: L {capture.LeftTriggerMin}–{capture.LeftTriggerMax}, R {capture.RightTriggerMin}–{capture.RightTriggerMax}";
        measurement = null;
    }

    private void Update()
    {
        try { UpdateRawTelemetry(); }
        catch (Exception e) { hidTelemetry.Text = e.Message; }
        if (slot.SelectedIndex < 0) return;
        try
        {
            uint index = (uint)slot.SelectedIndex;
            var state = ControllerMonitor.Read(index);
            model.Update(state);
            if (time.ElapsedMilliseconds - lastInfo >= 1000)
            {
                info = ControllerMonitor.Info(index);
                lastInfo = time.ElapsedMilliseconds;
                if (desktopStatus is not null) desktopStatus.Text = desktop.Status();
            }
            if (state is null)
            {
                status.Text = "Connect an XInput-compatible controller";
                values.Text = buttons.Text = packetRate.Text = "";
                if (previousPacket is not null || info is not null) ResetConnection();
                leftCurve?.Live(0); rightCurve?.Live(0);
                return;
            }
            status.Text = info is null ? "Connected" : $"{info.Type} · {info.Connection}\nBattery: {info.Battery}";
            var raw = state.Value;
            var left = profile.Left.Transform(raw.LeftX, raw.LeftY);
            var right = profile.Right.Transform(raw.RightX, raw.RightY);
            leftCurve?.Live(Magnitude(raw.LeftX, raw.LeftY));
            rightCurve?.Live(Magnitude(raw.RightX, raw.RightY));
            double lt = profile.LeftTrigger.Transform(raw.LeftTrigger), rt = profile.RightTrigger.Transform(raw.RightTrigger);
            values.Text = $"LX {left.X,6:0.00} LY {left.Y,6:0.00}\nRX {right.X,6:0.00} RY {right.Y,6:0.00}\n" +
                $"LT {lt,6:0.00} {(lt >= Math.Max(.01, profile.LeftTrigger.Activation) ? "active" : "idle")}  RT {rt,6:0.00} {(rt >= Math.Max(.01, profile.RightTrigger.Activation) ? "active" : "idle")}";
            var mapped = profile.Remap(raw.Pressed);
            buttons.Text = $"Physical: {(raw.Pressed == 0 ? "None" : raw.Pressed.ToString())}\nMapped: {(mapped == 0 ? "None" : mapped.ToString())}";
            snapshots++;
            if (previousPacket is not null && raw.Packet != previousPacket) packetChanges++;
            previousPacket = raw.Packet;
            if (rateWindow.Elapsed.TotalSeconds >= 1)
            {
                double elapsed = rateWindow.Elapsed.TotalSeconds;
                packetRate.Text = $"Observed polling: {snapshots / elapsed:0.0} samples/s · {packetChanges / elapsed:0.0} state changes/s";
                rateWindow.Restart();
                snapshots = packetChanges = 0;
            }
            Capture(raw);
        }
        catch (Exception e)
        {
            status.Text = e.Message;
            values.Text = buttons.Text = packetRate.Text = "";
            model.Update(null);
        }
    }
}
