using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class MemoryWindow : ModuleWindow
{
    public MemoryWindow(Window owner) : base(owner, "Memory",
        "Inspect memory pressure, paging and application working sets using Windows counters.")
    {
        Loaded += async (_, _) => await Run(Refresh);
    }

    private static string Mb(ulong bytes) => $"{bytes / 1048576d:N0} MiB";

    private async Task Refresh()
    {
        Cards.Children.Clear();
        var overview = Card("Memory pressure");
        Action(overview, "Refresh", Refresh);
        Action(overview, "Open virtual memory and performance settings", () =>
        {
            Process.Start(new ProcessStartInfo("SystemPropertiesPerformance.exe") { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });
        foreach (string line in await Task.Run(ReadPressure)) Detail(overview, line);
        var featureCard = Card("Windows memory management");
        try
        {
            var features = await Task.Run(MemoryAgent.Read);
            foreach (var (key, feature) in features)
            {
                var entry = new MemoryFeatureSetting(key).Entry();
                var card = Card(entry.Name);
                Detail(card, feature.Description);
                Detail(card, feature.Enabled ? "Enabled" : "Disabled");
                Action(card, feature.Enabled ? "Disable" : "Enable", async () =>
                {
                    Change(entry, feature.Enabled ? "1" : "0", feature.Enabled ? "0" : "1");
                    await Refresh();
                });
                var journal = entry.Journal(SettingCatalog.Root);
                if (journal.Pending is ChangeRecord saved)
                    Action(card, "Restore original", async () => { journal.Restore(entry.Setting, saved); await Refresh(); });
            }
            if (features.Count == 0) Detail(featureCard, "No compatible features reported.");
        }
        catch (Exception error) { Detail(featureCard, error.Message); }
        var processes = Card("Largest working sets");
        foreach (string line in await Task.Run(ReadProcesses)) Detail(processes, line);
        Action(processes, "Manage process memory priority", () =>
        {
            new ProcessWindow(Owner).ShowDialog();
            return Task.CompletedTask;
        });
        var paging = Card("Paging files");
        foreach (string line in await Task.Run(ReadPaging)) Detail(paging, line);
        Detail(paging, "Advanced · only existing manually managed page files can be changed here. Changes require a Windows restart.");
        try
        {
            foreach (var file in await Task.Run(PageFileConfig.Read))
            {
                var entry = new PageFileSetting(file.Name).Entry();
                var card = Card(entry.Name);
                var initial = new TextBox { Text = file.InitialSize.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                var maximum = new TextBox { Text = file.MaximumSize.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                Detail(card, "Initial size (MiB)"); card.Children.Add(initial);
                Detail(card, "Maximum size (MiB)"); card.Children.Add(maximum);
                Action(card, "Apply after restart", async () =>
                {
                    var target = PageFileConfig.Parse(initial.Text.Trim() + ":" + maximum.Text.Trim());
                    string desired = FormattableString.Invariant($"{target.Initial}:{target.Maximum}");
                    Change(entry, FormattableString.Invariant($"{file.InitialSize}:{file.MaximumSize}"), desired);
                    await Refresh();
                });
                var journal = entry.Journal(SettingCatalog.Root);
                if (journal.Pending is ChangeRecord saved)
                    Action(card, "Restore original", async () => { journal.Restore(entry.Setting, saved); await Refresh(); });
            }
        }
        catch (Exception error) { Detail(paging, error.Message); }
    }

    private static string[] ReadPressure()
    {
        var lines = new List<string>();
        try
        {
            using var query = new ManagementObjectSearcher("SELECT AvailableMBytes, CommittedBytes, CommitLimit, PagesPersec, PoolPagedBytes, PoolNonpagedBytes, StandbyCacheNormalPriorityBytes FROM Win32_PerfFormattedData_PerfOS_Memory");
            using var rows = query.Get();
            foreach (ManagementObject row in rows)
            {
                using (row)
                {
                    lines.Add($"Available: {row["AvailableMBytes"]} MiB");
                    lines.Add($"Commit: {Mb(Convert.ToUInt64(row["CommittedBytes"]))} / {Mb(Convert.ToUInt64(row["CommitLimit"]))}");
                    lines.Add($"Pages in/out per second: {row["PagesPersec"]}");
                    lines.Add($"Paged pool: {Mb(Convert.ToUInt64(row["PoolPagedBytes"]))} · Nonpaged pool: {Mb(Convert.ToUInt64(row["PoolNonpagedBytes"]))}");
                    lines.Add($"Normal-priority standby cache: {Mb(Convert.ToUInt64(row["StandbyCacheNormalPriorityBytes"]))}");
                }
            }
        }
        catch (Exception e) { lines.Add("Memory counters unavailable: " + e.Message); }
        return lines.ToArray();
    }

    private static string[] ReadProcesses()
    {
        var values = new List<(string Name, ulong Working, ulong Private)>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try { values.Add((process.ProcessName, (ulong)process.WorkingSet64, (ulong)process.PrivateMemorySize64)); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return values.OrderByDescending(item => item.Working).Take(30)
            .Select(item => $"{item.Name} · working set {Mb(item.Working)} · private {Mb(item.Private)}").ToArray();
    }

    private static string[] ReadPaging()
    {
        var values = new List<string>();
        try
        {
            using var query = new ManagementObjectSearcher("SELECT Name, AllocatedBaseSize, CurrentUsage, PeakUsage FROM Win32_PageFileUsage");
            using var rows = query.Get();
            foreach (ManagementObject row in rows)
                using (row) values.Add($"{row["Name"]} · allocated {row["AllocatedBaseSize"]} MiB · in use {row["CurrentUsage"]} MiB · peak {row["PeakUsage"]} MiB");
        }
        catch (Exception e) { values.Add("Paging information unavailable: " + e.Message); }
        if (values.Count == 0) values.Add("No active paging file reported.");
        return values.ToArray();
    }
}
