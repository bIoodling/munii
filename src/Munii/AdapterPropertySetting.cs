using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;

namespace Munii;

internal sealed class AdapterPropertySetting(Guid adapter, string key) : ICompareSetting
{
    public string Id => adapter.ToString("D") + "-" + key[1..];
    public string Read() => AdapterProperties.Read(adapter).Single(p => p.Key == key).Value;
    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        if (Read() != expected) throw new InvalidOperationException("Adapter property changed since preview.");
        var path = Path.Combine(AppContext.BaseDirectory, "admin", "munii-admin.exe");
        if (!File.Exists(path)) throw new InvalidOperationException("Administration helper is missing.");
        using var identity = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        var start = new ProcessStartInfo(path) { UseShellExecute = !elevated };
        if (!elevated) start.Verb = "runas";
        foreach (var argument in new[] { "--adapter-property", adapter.ToString("D"), key, expected, value })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start administration helper.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException("Windows could not verify the adapter property change.");
    }

    public SettingEntry Entry() => new(this, AdapterProperties.Supported[key], "Network",
        "Driver-reported adapter property. Most changes require a subsequent adapter restart.",
        Path.Combine("adapter-properties", Id),
        "https://learn.microsoft.com/en-us/powershell/module/netadapter/set-netadapteradvancedproperty",
        "Advanced", "Changes the selected adapter's documented hardware offload or power behavior.");

    public static IEnumerable<SettingEntry> Saved()
    {
        var directory = Path.Combine(SettingCatalog.Root, "adapter-properties");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
        {
            var id = Path.GetFileName(path);
            if (id.Length <= 37 || id[36] != '-' || !Guid.TryParseExact(id[..36], "D", out var adapter) ||
                !File.Exists(Path.Combine(path, "pending.json"))) continue;
            var key = "*" + id[37..];
            if (AdapterProperties.Supported.ContainsKey(key)) yield return new AdapterPropertySetting(adapter, key).Entry();
        }
    }
}
