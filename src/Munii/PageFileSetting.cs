using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;

namespace Munii;

internal sealed class PageFileSetting(string path) : ICompareSetting
{
    public string Id => "pagefile-" + char.ToUpperInvariant(path[0]);
    public string Read()
    {
        var file = PageFileConfig.Read().Single(p => string.Equals(p.Name, path, StringComparison.OrdinalIgnoreCase));
        return FormattableString.Invariant($"{file.InitialSize}:{file.MaximumSize}");
    }
    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        _ = PageFileConfig.Parse(value);
        if (Read() != expected) throw new InvalidOperationException("Page file settings changed since preview.");
        string helper = Path.Combine(AppContext.BaseDirectory, "admin", "munii-admin.exe");
        if (!File.Exists(helper)) throw new InvalidOperationException("Administration helper is missing.");
        using var identity = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        var start = new ProcessStartInfo(helper) { UseShellExecute = !elevated };
        if (!elevated) start.Verb = "runas";
        foreach (var argument in new[] { "--pagefile-size", path, expected, value }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start administration helper.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException("Windows could not verify the page file setting.");
    }
    public SettingEntry Entry() => new(this, "Page file size on " + path[..2], "Memory",
        "Changes an existing manually managed page file size. A restart is required for actual allocation.",
        Path.Combine("pagefile-recovery", Id), "https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-pagefilesetting",
        "Advanced", "Allows deliberate existing page file sizing. System-managed paging remains preferable for most users.");
    public static IEnumerable<SettingEntry> Saved()
    {
        for (char drive = 'A'; drive <= 'Z'; drive++)
        {
            var entry = new PageFileSetting(drive + @":\pagefile.sys").Entry();
            if (File.Exists(Path.Combine(SettingCatalog.Root, entry.JournalFolder, "pending.json"))) yield return entry;
        }
    }
}
