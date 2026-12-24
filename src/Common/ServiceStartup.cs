using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Munii;

internal static class ServiceStartup
{
    public static readonly IReadOnlyDictionary<string, string> Supported = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Fax"] = "Fax",
        ["MapsBroker"] = "Downloaded Maps Manager",
        ["RetailDemo"] = "Retail Demo Service",
        ["WMPNetworkSvc"] = "Windows Media Player Network Sharing",
        ["XblAuthManager"] = "Xbox Live Auth Manager",
        ["XblGameSave"] = "Xbox Live Game Save",
        ["XboxNetApiSvc"] = "Xbox Live Networking",
        ["WSearch"] = "Windows Search",
        ["PrintNotify"] = "Printer Extensions and Notifications",
        ["Spooler"] = "Print Spooler"
    };

    public static string Read(string service)
    {
        if (!Supported.ContainsKey(service)) throw new ArgumentException("Unsupported service.");
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service);
        if (key?.GetValue("Start") is not int start) throw new InvalidOperationException("Service is unavailable.");
        return start switch
        {
            2 => key.GetValue("DelayedAutoStart") is int delay && delay != 0 ? "delayed-auto" : "auto",
            3 => "demand",
            4 => "disabled",
            _ => throw new InvalidOperationException("Unsupported service startup type.")
        };
    }

    public static void Change(string service, string expected, string desired)
    {
        if (!Supported.ContainsKey(service) || expected is not ("auto" or "delayed-auto" or "demand" or "disabled") ||
            desired is not ("auto" or "delayed-auto" or "demand" or "disabled"))
            throw new ArgumentException("Unsupported service startup configuration.");
        if (Read(service) != expected) throw new InvalidOperationException("Service startup configuration changed.");
        var path = Path.Combine(Environment.SystemDirectory, "sc.exe");
        var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in new[] { "config", service, "start=", desired })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Service Control Manager unavailable.");
        if (!process.WaitForExit(15000))
        {
            process.Kill();
            throw new IOException("Service Control Manager operation timed out.");
        }
        if (process.ExitCode != 0 || Read(service) != desired)
            throw new IOException("Service startup configuration could not be verified.");
    }
}
