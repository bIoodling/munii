using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class CpuWindow : ModuleWindow
{
    private sealed record GoalChoice(CpuGoal Goal)
    {
        public override string ToString() => CpuRecommendations.Name(Goal);
    }

    private readonly TextBlock identity = Text();
    private readonly TextBlock topology = Text();
    private readonly TextBlock clocks = Text();
    private readonly TextBlock thermal = Text();
    private readonly TextBlock battery = Text();
    private readonly TextBlock power = Text();
    private readonly TextBlock guidance = Text();
    private readonly TextBlock preview = Text();
    private readonly TextBlock result = Text();
    private readonly ComboBox goals = new();
    private CpuPowerSnapshot? snapshot;
    private CpuRecommendation? recommendation;
    private bool closed;

    public CpuWindow(Window owner) : base(owner, "CPU & thermals",
        "Processor topology, Windows power-manager readings, platform cooling telemetry and reversible CPU recommendations.")
    {
        var cpu = Card("Detected processor");
        cpu.Children.Add(identity);
        cpu.Children.Add(topology);

        var performance = Card("Frequency and thermal limit");
        performance.Children.Add(clocks);
        Detail(performance, "These readings are Windows power-manager clock and limit estimates. Modern processors may operate at different effective frequencies.");
        Action(performance, "Capture five clock samples", SampleClocks);

        var zones = Card("Platform thermal zones");
        zones.Children.Add(thermal);
        Detail(zones, "ACPI zones depend on firmware exposure. A zone may refer to the chassis or another component and does not identify the CPU die temperature.");

        var batteryCard = Card("Power source and battery");
        batteryCard.Children.Add(power);
        batteryCard.Children.Add(battery);
        Action(batteryCard, "Refresh hardware readings", Refresh);
        Action(batteryCard, "Open Windows power settings", () =>
        {
            OpenSettings("ms-settings:powersleep");
            return Task.CompletedTask;
        });

        var recommendations = Card("Hardware-aware CPU recommendations");
        recommendations.Children.Add(guidance);
        Detail(recommendations, "Select a goal for the active Windows plan and current AC or battery source. Review supported policy changes before applying.");
        System.Windows.Automation.AutomationProperties.SetName(goals, "CPU power goal");
        recommendations.Children.Add(goals);
        goals.SelectionChanged += (_, _) =>
        {
            recommendation = null;
            preview.Text = "Preview the selected goal to inspect available changes.";
            result.Text = "";
        };
        Action(recommendations, "Preview recommendation", Preview);
        recommendations.Children.Add(preview);
        Action(recommendations, "Apply previewed recommendation", Apply);
        recommendations.Children.Add(result);
        Action(recommendations, "Use installed Windows Balanced plan", UseBalanced);

        Loaded += async (_, _) => await Run(Refresh);
        Closed += (_, _) => closed = true;
    }

    private static TextBlock Text() => new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };

    private async Task Refresh()
    {
        var current = await Task.Run(CpuPowerDiagnostics.Read);
        if (closed) return;
        snapshot = current;
        recommendation = null;
        identity.Text = current.Processors.Count == 0 ? "Processor identity unavailable." :
            string.Join("\n", current.Processors.Select(p => $"{p.Name} · {p.Vendor}" +
                (p.MaximumMhz is uint maximum && maximum > 0 ? $" · reported maximum {maximum:N0} MHz" : "")));
        topology.Text = current.Topology?.Describe() ?? "Processor topology unavailable.";
        clocks.Text = ClockText(current.Clocks);
        thermal.Text = current.Thermal.Count == 0
            ? "No readable platform thermal zone was reported by Windows."
            : string.Join("\n", current.Thermal.Select(t =>
                $"{t.Zone}\n{t.Celsius:0.0} °C" +
                (t.PassiveTrip is double passive ? $" · passive trip {passive:0.0} °C" : "") +
                (t.CriticalTrip is double critical ? $" · critical trip {critical:0.0} °C" : "")));
        power.Text = PowerText(current);
        battery.Text = BatteryText(current);
        var advice = new List<string>();
        if (current.Hybrid)
            advice.Add("Multiple processor efficiency classes detected. Windows can choose appropriate cores through its scheduler and power controls. The recommendations preserve affinity and class-specific scheduling.");
        if (current.X3d)
            advice.Add("Ryzen X3D processor family detected. Begin with the vendor-recommended chipset/firmware configuration and compare supported Windows power policies. No CCD assignments or hardware tuning values are inferred from a model name.");
        if (current.IsMobile)
            advice.Add("Mobile or battery-backed system detected. Recommendations distinguish plugged-in and battery use and preserve the inactive bank.");
        if (!current.Hybrid && !current.X3d && !current.IsMobile)
            advice.Add("Standard processor policy controls are available where the active plan exposes them. Existing firmware limits and core parking remain independent.");
        if (current.Power?.AcLine == 0)
            advice.Add("On battery: AC responsiveness recommendations are unavailable.");
        if (current.Power?.AcLine is not (0 or 1))
            advice.Add("Power source is unknown: recommendation writes are unavailable until Windows reports the source.");
        guidance.Text = string.Join("\n", advice);
        var previous = (goals.SelectedItem as GoalChoice)?.Goal;
        var choices = CpuRecommendations.Goals(current).Select(g => new GoalChoice(g)).ToArray();
        goals.ItemsSource = choices;
        goals.SelectedItem = choices.FirstOrDefault(g => g.Goal == previous) ?? choices.FirstOrDefault();
        preview.Text = "Preview the selected goal to inspect available changes.";
    }

    private async Task SampleClocks()
    {
        var samples = new List<IReadOnlyList<ProcessorPowerReading>>();
        for (int i = 0; i < 5; i++)
        {
            samples.Add(await Task.Run(CpuPowerDiagnostics.Clocks));
            if (i != 4) await Task.Delay(1000);
        }
        if (closed) return;
        var all = samples.SelectMany(s => s).ToArray();
        var average = samples.Where(s => s.Any(p => p.CurrentMhz > 0))
            .Select(s => s.Where(p => p.CurrentMhz > 0).Average(p => (double)p.CurrentMhz)).ToArray();
        clocks.Text = ClockText(samples[^1]) +
            (average.Length > 0 ? $"\nFive-sample observed mean-frequency range: {average.Min():N0}–{average.Max():N0} MHz across {average.Length} successful samples." : "") +
            (all.Length > 0 ? $" Observed {all.Count(p => p.LimitMhz > 0 && p.LimitMhz < p.MaximumMhz)} processor-limit readings below specified maximum." : "");
    }

    private static string ClockText(IReadOnlyList<ProcessorPowerReading> values)
    {
        if (values.Count == 0) return "Windows processor power information unavailable.";
        var active = values.Where(p => p.CurrentMhz > 0).ToArray();
        var limits = values.Where(p => p.LimitMhz is > 0 and < 20000).ToArray();
        return $"{values.Count} logical processor records · specified maximum {values.Min(p => p.MaximumMhz):N0}–{values.Max(p => p.MaximumMhz):N0} MHz" +
            (active.Length == 0 ? "\nCurrent frequency unavailable." :
                $"\nCurrent reported frequency: {active.Min(p => p.CurrentMhz):N0}–{active.Max(p => p.CurrentMhz):N0} MHz · mean {active.Average(p => (double)p.CurrentMhz):N0} MHz") +
            (limits.Length == 0 ? "\nFrequency limit unavailable." :
                $"\nReported frequency limit {limits.Min(p => p.LimitMhz):N0}–{limits.Max(p => p.LimitMhz):N0} MHz · {limits.Count(p => p.LimitMhz < p.MaximumMhz)} below specified maximum.");
    }

    private static string PowerText(CpuPowerSnapshot current)
    {
        string plan = current.Plans.FirstOrDefault(p => p.Id == current.ActivePlan)?.Name ?? "Windows plan";
        if (current.Power is not { } p) return $"Active power plan: {plan}\nPower status unavailable.";
        string source = p.AcLine switch { 1 => "Connected to AC", 0 => "On battery", _ => "Unknown power source" };
        string state = p.BatteryFlag switch
        {
            128 => "No system battery reported.", 255 => "Battery status unknown.",
            _ => (p.BatteryPercent <= 100 ? $"{p.BatteryPercent}% charge" : "Charge unavailable") +
                ((p.BatteryFlag & 8) != 0 ? " · charging" : "") +
                (p.Saver == 1 ? " · battery saver active" : "")
        };
        return $"Active plan: {plan}\n{source} · {state}" +
            (p.AcLine == 0 && p.RemainingSeconds != uint.MaxValue
                ? $"\nWindows remaining-time estimate: {TimeSpan.FromSeconds(p.RemainingSeconds).TotalHours:0.0} hours." : "");
    }

    private static string BatteryText(CpuPowerSnapshot current)
    {
        if (current.Batteries.Count == 0)
            return current.HasBattery ? "Detailed battery capacity and cycle data are unavailable from the driver." : "";
        return string.Join("\n\n", current.Batteries.Select(b =>
        {
            string Capacity(uint? value) => value is not uint n ? "Unavailable" :
                b.Relative == false ? $"{n / 1000d:N1} Wh" : $"{n:N0} {(b.Relative == true ? "relative units" : "reported units")}";
            string Rate(uint? value) => value is not uint n ? "Unavailable" :
                b.Relative == false ? $"{n / 1000d:N2} W" : $"{n:N0} reported rate units";
            var rows = new List<string> { b.Name,
                $"Design capacity: {Capacity(b.Design)} · full charge: {Capacity(b.Full)} · remaining: {Capacity(b.Remaining)}" };
            if (b.Design is uint design && design > 0 && b.Full is uint full)
                rows.Add($"Reported full-charge/design ratio: {full / (double)design:P1}");
            if (b.Cycles is uint cycles) rows.Add($"Driver-reported charge cycles: {cycles:N0}");
            if (b.Voltage is uint voltage && voltage > 0) rows.Add($"Voltage: {voltage / 1000d:0.00} V");
            if (b.Charging) rows.Add("Charging: " + Rate(b.ChargeRate));
            if (b.Discharging) rows.Add("Discharging: " + Rate(b.DischargeRate));
            return string.Join("\n", rows);
        }));
    }

    private async Task Preview()
    {
        if (snapshot is not { } current || goals.SelectedItem is not GoalChoice goal)
            throw new InvalidOperationException("A supported hardware and power-source recommendation is unavailable.");
        var proposed = await Task.Run(() => CpuRecommendations.Preview(current, goal.Goal));
        if (closed) return;
        recommendation = proposed;
        string changes = proposed.Changes.Count == 0 ? "No eligible changes." : string.Join("\n\n",
            proposed.Changes.Select(c =>
            {
                var policy = (PowerPolicy)c.Change.Entry.Setting;
                return $"{c.Change.Entry.Name}: {c.Change.Expected} → {c.Change.Desired} {policy.Definition.Unit}\n{c.Explanation}";
            }));
        preview.Text = $"{CpuRecommendations.Name(proposed.Goal)} · {(proposed.Battery ? "Battery" : "Plugged in")}\n\n{changes}\n\n" +
            string.Join("\n", proposed.Notes);
    }

    private async Task Apply()
    {
        if (recommendation is not { Changes.Count: > 0 } selected)
            throw new InvalidOperationException("Preview a recommendation containing eligible changes first.");
        if (MessageBox.Show(this, $"Apply {selected.Changes.Count} Windows power-policy changes to the active plan's {(selected.Battery ? "battery" : "AC")} bank? Original values are retained for recovery. Performance, heat and energy consumption may change.",
            "Apply CPU recommendation", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        var outcome = await Task.Run(() => CpuRecommendations.Apply(selected));
        if (closed) return;
        recommendation = null;
        result.Text = outcome.Message;
        if (outcome.Success) await Preview();
    }

    private async Task UseBalanced()
    {
        if (snapshot is not { } current || !Guid.TryParse(current.ActivePlan, out _)) throw new InvalidOperationException("Read power plans first.");
        var balanced = current.Plans.FirstOrDefault(p => p.Id == PowerPresets.Balanced)
            ?? throw new InvalidOperationException("The standard Windows Balanced plan is not installed.");
        var setting = new PowerPlan();
        var entry = new SettingEntry(setting, "Active power plan", "Power", "Switches between installed Windows plans.",
            "power-recovery", "https://learn.microsoft.com/en-us/windows/win32/power/managing-power-schemes", "Advanced",
            "Uses the installed Balanced plan.");
        Change(entry, current.ActivePlan, balanced.Id);
        await Refresh();
    }
}
