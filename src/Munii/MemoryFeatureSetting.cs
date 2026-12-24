using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;

namespace Munii;

internal sealed class MemoryFeatureSetting(string key) : ICompareSetting
{
    public string Id => key;
    public string Read() => MemoryAgent.Read().Single(x => x.Key == key).Feature.Enabled ? "1" : "0";
    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        if (Read() != expected) throw new InvalidOperationException("Memory feature changed since preview.");
        var path = Path.Combine(AppContext.BaseDirectory, "admin", "munii-admin.exe");
        if (!File.Exists(path)) throw new InvalidOperationException("Administration helper is missing.");
        using var identity = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        var start = new ProcessStartInfo(path) { UseShellExecute = !elevated };
        if (!elevated) start.Verb = "runas";
        foreach (var argument in new[] { "--memory-feature", key, expected, value }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start administration helper.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException("Windows could not verify the memory feature change.");
    }
    public SettingEntry Entry() => new(this, key switch
    {
        "MemoryCompression" => "Memory compression",
        "PageCombining" => "Page combining",
        "ApplicationLaunchPrefetching" => "Application launch prefetching",
        "ApplicationPreLaunch" => "Application prelaunch",
        _ => "Memory management operation API"
    }, "Memory", MemoryAgent.Supported[key], Path.Combine("memory-recovery", key),
        "https://learn.microsoft.com/en-us/powershell/module/mmagent/enable-mmagent",
        "Advanced", "Changes Windows memory agent behavior. Workload and hardware determine the outcome.");
    public static IEnumerable<SettingEntry> Saved()
    {
        foreach (string key in MemoryAgent.Supported.Keys)
        {
            var entry = new MemoryFeatureSetting(key).Entry();
            if (File.Exists(Path.Combine(SettingCatalog.Root, entry.JournalFolder, "pending.json"))) yield return entry;
        }
    }
}
