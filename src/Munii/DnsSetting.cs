using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace Munii;

internal sealed class DnsSetting(Guid adapter, string? helperPath = null) : ICompareSetting
{
    public string Id => "ipv4-dns-" + adapter.ToString("D");
    public string Read() => DnsConfiguration.Read(adapter);

    public void Write(string value) => WriteExpected(Read(), value);

    public void WriteExpected(string expected, string value)
    {
        string desired = DnsConfiguration.Normalize(value);
        if (Read() != expected) throw new InvalidOperationException("DNS changed since preview.");
        if (desired == expected) return;
        Invoke(adapter, expected, desired, helperPath);
        if (Read() != desired) throw new InvalidOperationException("The DNS helper did not verify the requested configuration.");
    }

    internal static void Invoke(Guid adapter, string expected, string desired, string? helperPath = null)
    {
        string executable = helperPath ?? Path.Combine(AppContext.BaseDirectory, "admin", "munii-admin.exe");
        if (!File.Exists(executable)) throw new InvalidOperationException("The installed DNS administration helper is missing.");
        using var user = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        var start = new ProcessStartInfo(executable) { UseShellExecute = !elevated };
        if (!elevated) start.Verb = "runas";
        foreach (var argument in new[] { "--ipv4-dns", adapter.ToString("D"), expected, desired })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the DNS administration helper.");
        // Wait for the narrowly scoped helper to finish before deciding whether rollback is necessary.
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Windows DNS operation failed ({process.ExitCode}). Check privileges, network policy and adapter availability.");
    }

    public static bool TryParse(string name, out DnsSetting? setting)
    {
        setting = null;
        const string prefix = "ipv4-dns-";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(name[prefix.Length..], "D", out var id))
            return false;
        var candidate = new DnsSetting(id);
        if (candidate.Id != name) return false;
        setting = candidate;
        return true;
    }
}
