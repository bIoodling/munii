using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Munii;

internal sealed record SettingEntry(ISetting Setting, string Name, string Category, string Description,
    string JournalFolder, string Source, string Risk, string Benefit)
{
    public string Id => Setting.Id;
    public ChangeJournal Journal(string root) => new(Path.Combine(root, JournalFolder));
    public string Display(string value)
    {
        if (Setting is RegistryDwordSetting) return RegistryDwordSetting.Display(value);
        if (Setting is InputSetting input) return input.Display(value);
        if (Setting is StartupSetting) return StartupSetting.Describe(value);
        if (Setting is GameConfigSetting game) return game.Display(value);
        if (Setting is DisplaySetting)
            return DisplaySetting.Decode(value).ToString();
        if (Setting is PowerPlan)
            return PowerPlan.Available().FirstOrDefault(plan => plan.Id == value)?.Name ?? value;
        return value;
    }
}

internal static class SettingCatalog
{
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "munii");

    public static IReadOnlyList<SettingEntry> All =>
        new[] { new SettingEntry(new PowerPlan(), "Active power plan", "Power",
            "Switch between installed Windows power plans.", "power-recovery",
            "https://learn.microsoft.com/en-us/windows/win32/power/managing-power-schemes",
            "Advanced", "Select an appropriate energy and performance tradeoff. No FPS increase is guaranteed.") }
        .Concat(InputSetting.All.Select(setting => Create(setting, "Keyboard and mouse")))
        .Concat(InputSetting.Desktop.Select(setting => Create(setting, "Desktop effects")))
        .Concat(WindowsPolicyCatalog.Definitions.Select(WindowsPolicyWindow.Entry))
        .Concat(SavedPolicies())
        .Concat(SavedDisplays())
        .Concat(SavedProcesses())
        .Concat(SavedDns())
        .Concat(StartupSetting.Saved())
        .Concat(GameConfigSetting.RecoveryEntries())
        .Concat(AudioSetting.Saved())
        .Concat(NvidiaSetting.Saved())
        .Concat(AdapterPropertySetting.Saved())
        .Concat(DdcSetting.Saved())
        .Concat(ScalingSetting.Saved())
        .Concat(ServiceStartupSetting.Saved())
        .Concat(TempFileSetting.Saved())
        .Concat(MemoryFeatureSetting.Saved())
        .Concat(ScheduledTaskSetting.Saved())
        .Concat(PageFileSetting.Saved())
        .Concat(NativeDesktopSetting.Entries())
        .Append(new MouseAccelerationSetting().Entry)
        .ToArray();

    private static IEnumerable<SettingEntry> SavedDns()
    {
        var directory = Path.Combine(Root, "network-recovery");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(path);
            if (!File.Exists(Path.Combine(path, "pending.json")) || !DnsSetting.TryParse(name, out var setting) || setting is null)
                continue;
            yield return new SettingEntry(setting, "IPv4 DNS source and servers", "Network",
                "Restores exact automatic or static DNS state for the identified interface.",
                Path.Combine("network-recovery", name), "https://learn.microsoft.com/en-us/windows/win32/api/netioapi/nf-netioapi-setinterfacednssettings",
                "Advanced", "Changes DNS resolution configuration. Does not alter game traffic routing.");
        }
    }

    private static IEnumerable<SettingEntry> SavedProcesses()
    {
        var directory = Path.Combine(Root, "process-recovery");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
        {
            string id = Path.GetFileName(path);
            if (!File.Exists(Path.Combine(path, "pending.json")) || !ProcessSetting.TryParse(id, out var setting) || setting is null) continue;
            yield return new SettingEntry(setting, "Process " + setting.Control, "Processes",
                "A lifetime-scoped process change. Exited processes cannot retain changes.",
                Path.Combine("process-recovery", id), "https://learn.microsoft.com/en-us/windows/win32/api/_processthreadsapi/",
                "Advanced", "Controls scheduling or memory priority for the selected running process.");
        }
    }

    private static IEnumerable<SettingEntry> SavedDisplays()
    {
        var directory = Path.Combine(Root, "display-recovery");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
        {
            string id = Path.GetFileName(path);
            if (!File.Exists(Path.Combine(path, "pending.json"))) continue;
            if (BrightnessSetting.IsIdentifier(id))
            {
                yield return new SettingEntry(new BrightnessSetting(id), "Display brightness", "Display",
                    "Restores the saved brightness level of the identified WMI monitor.", Path.Combine("display-recovery", id),
                    "https://learn.microsoft.com/en-us/windows/win32/wmicoreprov/wmimonitorbrightness",
                    "Advanced", "Adjusts actual hardware brightness where Windows exposes controls.");
                continue;
            }
            if (!DisplaySetting.IsIdentifier(id)) continue;
            yield return new SettingEntry(new DisplaySetting(id), "Display mode", "Display",
                "Restores a verified graphics mode on the same identified monitor.",
                Path.Combine("display-recovery", id),
                "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw",
                "Advanced", "Changes display resolution and refresh rate using installed driver modes.");
        }
    }

    private static IEnumerable<SettingEntry> SavedPolicies()
    {
        var directory = Path.Combine(Root, "power-policies");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
        {
            var folder = Path.GetFileName(path);
            if (!File.Exists(Path.Combine(path, "pending.json"))) continue;
            foreach (var definition in PowerPolicy.Definitions)
            {
                var prefix = definition.Id + "-";
                if (!folder.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var suffix = folder[prefix.Length..];
                if (suffix.Length != 39 || !Guid.TryParseExact(suffix[..36], "D", out var plan) ||
                    (suffix[36..] != "-ac" && suffix[36..] != "-dc")) continue;
                bool battery = suffix.EndsWith("-dc", StringComparison.Ordinal);
                var policy = new PowerPolicy(plan, definition, battery);
                yield return new SettingEntry(policy, definition.Name + (battery ? " (battery)" : " (AC)"),
                    definition.Category + " · " + plan, definition.Description, Path.Combine("power-policies", folder),
                    definition.Source, "Advanced", "Controls a documented plan policy. Benefit depends on hardware and workload.");
            }
        }
    }

    private static SettingEntry Create(InputSetting setting, string category) =>
        new(setting, setting.Name, category, setting.Description, setting.Id,
            "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow",
            "Safe", "Changes desktop behavior. Gaming performance benefits have not been established.");
}
