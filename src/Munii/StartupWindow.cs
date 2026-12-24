using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;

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
