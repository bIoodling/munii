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
        if (Setting is InputSetting input) return input.Display(value);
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
        .ToArray();

    private static SettingEntry Create(InputSetting setting, string category) =>
        new(setting, setting.Name, category, setting.Description, setting.Id,
            "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow",
            "Safe", "Changes desktop behavior. Gaming performance benefits have not been established.");
}
