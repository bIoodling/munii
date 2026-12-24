using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Munii;

internal sealed record AdapterPropertyInfo(string Key, string Name, string Value, string[] Choices, string[] Labels);

internal static class AdapterProperties
{
    internal static readonly IReadOnlyDictionary<string, string> Supported = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["*RSS"] = "Receive side scaling",
        ["*InterruptModeration"] = "Interrupt moderation",
        ["*FlowControl"] = "Ethernet flow control",
        ["*IPChecksumOffloadIPv4"] = "IPv4 header checksum offload",
        ["*TCPChecksumOffloadIPv4"] = "IPv4 TCP checksum offload",
        ["*TCPChecksumOffloadIPv6"] = "IPv6 TCP checksum offload",
        ["*UDPChecksumOffloadIPv4"] = "IPv4 UDP checksum offload",
        ["*UDPChecksumOffloadIPv6"] = "IPv6 UDP checksum offload",
        ["*LsoV2IPv4"] = "IPv4 large send offload",
        ["*LsoV2IPv6"] = "IPv6 large send offload",
        ["*RscIPv4"] = "IPv4 receive segment coalescing",
        ["*RscIPv6"] = "IPv6 receive segment coalescing",
        ["*JumboPacket"] = "Jumbo frame size",
        ["*EnergyEfficientEthernet"] = "Energy-efficient Ethernet",
        ["*WakeOnMagicPacket"] = "Wake on magic packet",
        ["*WakeOnPattern"] = "Wake on network pattern"
    };

    private static string Prefix(Guid adapter) =>
        "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; " +
        "$a = @(Get-NetAdapter -IncludeHidden | Where-Object { [guid]$_.InterfaceGuid -eq [guid]'" + adapter.ToString("D") + "' }); " +
        "if ($a.Count -ne 1) { throw 'Adapter unavailable' }; " +
        "$name = [System.Management.Automation.WildcardPattern]::Escape($a[0].Name); " +
        "$props = @(Get-NetAdapterAdvancedProperty -Name $name -AllProperties -IncludeHidden); ";

    private static string Run(string script)
    {
        var path = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + script)) })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Could not access Windows network adapter provider.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(20000))
        {
            process.Kill(true);
            throw new IOException("Network adapter provider timed out.");
        }
        if (process.ExitCode != 0) throw new IOException("Network adapter provider failed: " + errors.GetAwaiter().GetResult().Trim());
        return output.GetAwaiter().GetResult();
    }

    public static IReadOnlyList<AdapterPropertyInfo> Read(Guid adapter)
    {
        var script = Prefix(adapter) +
            "$out = @($props | ForEach-Object { [pscustomobject]@{ Key = [string]$_.RegistryKeyword; Name = [string]$_.DisplayName; " +
            "Value = [string](@($_.RegistryValue)[0]); Choices = @($_.ValidRegistryValues | ForEach-Object { [string]$_ }); " +
            "Labels = @($_.ValidDisplayValues | ForEach-Object { [string]$_ }) } }); ConvertTo-Json -InputObject $out -Compress -Depth 4";
        var properties = JsonSerializer.Deserialize<AdapterPropertyInfo[]>(Run(script)) ?? [];
        return properties.Where(p => Supported.ContainsKey(p.Key) && p.Choices.Length > 0 &&
            IsNumeric(p.Value) && p.Choices.All(IsNumeric) && p.Choices.Contains(p.Value)).DistinctBy(p => p.Key).ToArray();
    }

    private static bool IsNumeric(string value) => value.Length is > 0 and <= 10 && value.All(ch => ch is >= '0' and <= '9');

    public static void Change(Guid adapter, string key, string expected, string desired)
    {
        if (!Supported.ContainsKey(key) || !IsNumeric(expected) || !IsNumeric(desired))
            throw new ArgumentException("Unsupported adapter property value.");
        var script = Prefix(adapter) +
            "$p = @($props | Where-Object { $_.RegistryKeyword -ceq '" + key + "' }); " +
            "if ($p.Count -ne 1 -or @($p[0].RegistryValue).Count -ne 1 -or [string](@($p[0].RegistryValue)[0]) -cne '" + expected + "') { throw 'Adapter property changed' }; " +
            "if (@($p[0].ValidRegistryValues | ForEach-Object { [string]$_ }) -cnotcontains '" + desired + "') { throw 'Value unsupported by installed driver' }; " +
            "Set-NetAdapterAdvancedProperty -InputObject $p[0] -RegistryValue '" + desired + "' -NoRestart -Confirm:$false; " +
            "$new = @(Get-NetAdapterAdvancedProperty -Name $name -AllProperties -IncludeHidden | Where-Object { $_.RegistryKeyword -ceq '" + key + "' }); " +
            "if ($new.Count -ne 1 -or [string](@($new[0].RegistryValue)[0]) -cne '" + desired + "') { throw 'Adapter property verification failed' };";
        _ = Run(script);
    }
}
