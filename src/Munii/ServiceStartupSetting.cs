using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace Munii;

internal sealed class ServiceStartupSetting(string service) : ICompareSetting
{
    public string Id => service;
    public string Read() => ServiceStartup.Read(service);
    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        if (Read() != expected) throw new InvalidOperationException("Service configuration changed since preview.");
        var path = Path.Combine(AppContext.BaseDirectory, "admin", "munii-admin.exe");
        if (!File.Exists(path)) throw new InvalidOperationException("Administration helper is missing.");
        using var identity = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        var start = new ProcessStartInfo(path) { UseShellExecute = !elevated };
        if (!elevated) start.Verb = "runas";
        foreach (var argument in new[] { "--service-startup", service, expected, value })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start administration helper.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new IOException("Windows could not verify the service startup setting.");
    }
    public SettingEntry Entry() => new(this, ServiceStartup.Supported[service], "Services",
        "Changes the service startup mode without stopping the current service.",
        Path.Combine("service-recovery", Id),
        "https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/sc-config",
        "Advanced", "Controls startup of an optional Windows feature; disabling may remove its functionality.");
    public static IEnumerable<SettingEntry> Saved()
    {
        foreach (var service in ServiceStartup.Supported.Keys)
        {
            var entry = new ServiceStartupSetting(service).Entry();
            if (File.Exists(Path.Combine(SettingCatalog.Root, entry.JournalFolder, "pending.json"))) yield return entry;
        }
    }
}
