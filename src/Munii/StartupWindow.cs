using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class StartupWindow : ModuleWindow
{
    public StartupWindow(Window owner) : base(owner, "Startup and services",
        "Choose what starts at sign-in and inspect installed Windows services.")
    {
        Loaded += async (_, _) => await Run(Refresh);
    }

    private async Task Refresh()
    {
        Cards.Children.Clear();
        var actions = Card("Startup applications");
        Detail(actions, "Current-user Run entries can be disabled here and restored through Recovery. Other startup sources are managed in Windows.");
        Action(actions, "Open Windows startup settings", () => { OpenSettings("ms-settings:startupapps"); return Task.CompletedTask; });
        Action(actions, "Refresh", Refresh);
        var entries = StartupSetting.Available().Select(s => s.Entry()).Concat(StartupSetting.Saved())
            .DistinctBy(e => e.Id).OrderBy(e => e.Name).ToArray();
        foreach (var entry in entries)
        {
            var card = Card(entry.Name);
            try
            {
                string current = entry.Setting.Read();
                var record = entry.Journal(SettingCatalog.Root).Pending;
                Detail(card, current == "absent" ? "Disabled by munii" : "Enabled at sign-in");
                if (record is not null && current == record.Desired)
                    Action(card, "Restore original startup entry", async () =>
                    {
                        entry.Journal(SettingCatalog.Root).Restore(entry.Setting, record);
                        await Refresh();
                    });
                else if (record is null && current != "absent")
                    Action(card, "Disable at sign-in", async () => { Change(entry, current, "absent"); await Refresh(); });
                else Detail(card, "Resolve the saved state through Recovery.");
            }
            catch (Exception e) { Detail(card, e.Message); }
        }
        if (entries.Length == 0) Detail(actions, "No supported startup entries found.");
        var taskCard = Card("Scheduled background tasks");
        Detail(taskCard, "Only tasks running as this user outside the Windows system task folder can be changed. Task access permissions still apply.");
        try
        {
            var tasks = await Task.Run(ScheduledTaskSetting.Discover);
            if (tasks.Count == 0) Detail(taskCard, "No compatible tasks found.");
            foreach (var task in tasks)
            {
                var entry = new ScheduledTaskSetting(task.Path, task.Name).Entry();
                var card = Card(task.Name);
                Detail(card, task.State + (task.Enabled ? " · Enabled" : " · Disabled"));
                Action(card, task.Enabled ? "Disable task" : "Enable task", async () =>
                {
                    Change(entry, task.Enabled ? "1" : "0", task.Enabled ? "0" : "1");
                    await Refresh();
                });
            }
        }
        catch (Exception error) { Detail(taskCard, error.Message); }
        var optional = Card("Optional service configuration");
        Detail(optional, "Advanced · changes affect future starts. Disabling a service may break search, printing, Xbox features or dependent applications. No service is stopped automatically.");
        foreach (var service in ServiceStartup.Supported.Keys)
        {
            var entry = new ServiceStartupSetting(service).Entry();
            try
            {
                string current = entry.Setting.Read();
                var card = Card(entry.Name);
                Detail(card, "Current startup mode: " + current);
                var choices = new ComboBox { ItemsSource = new[] { "auto", "delayed-auto", "demand", "disabled" }, SelectedItem = current };
                card.Children.Add(choices);
                Action(card, "Apply startup mode", async () =>
                {
                    if (choices.SelectedItem is string value) { Change(entry, current, value); await Refresh(); }
                });
                var journal = entry.Journal(SettingCatalog.Root);
                if (journal.Pending is ChangeRecord saved)
                    Action(card, "Restore original", async () => { journal.Restore(entry.Setting, saved); await Refresh(); });
            }
            catch (InvalidOperationException) { }
        }
        var services = Card("Service inventory");
        Action(services, "Open Windows Services", () =>
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("services.msc") { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });
        foreach (var line in await Task.Run(ReadServices)) Detail(services, line);
    }

    private static string[] ReadServices()
    {
        try
        {
            using var search = new ManagementObjectSearcher("SELECT DisplayName, State, StartMode FROM Win32_Service");
            using var rows = search.Get();
            var items = new List<string>();
            foreach (ManagementObject row in rows)
            {
                using (row) items.Add($"{row["DisplayName"]} · {row["State"]} · {row["StartMode"]}");
            }
            return items.OrderBy(s => s).ToArray();
        }
        catch (Exception e) { return ["Service inventory unavailable: " + e.Message]; }
    }
}
