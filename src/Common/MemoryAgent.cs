using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Munii;

internal sealed record MemoryFeature(string Name, string Description, bool Enabled);
internal static class MemoryAgent
{
    public static readonly IReadOnlyDictionary<string, string> Supported = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MemoryCompression"] = "Compresses eligible memory pages to reduce paging pressure.",
        ["PageCombining"] = "Combines identical memory pages where Windows supports the feature.",
        ["ApplicationLaunchPrefetching"] = "Uses application launch history to prefetch resources.",
        ["ApplicationPreLaunch"] = "Allows Windows to prepare likely application launches in advance.",
        ["OperationAPI"] = "Enables the documented memory management operation API where present."
    };

    public static IReadOnlyList<(string Key, MemoryFeature Feature)> Read()
    {
        string script = "$ErrorActionPreference = 'Stop'; Get-MMAgent | Select-Object " +
            string.Join(",", Supported.Keys) + " | ConvertTo-Json -Compress";
        using var json = JsonDocument.Parse(WindowsPowerShell.Run(script));
        var result = new List<(string, MemoryFeature)>();
        foreach (var (key, description) in Supported)
        {
            if (!json.RootElement.TryGetProperty(key, out var value) ||
                value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) continue;
            result.Add((key, new MemoryFeature(key, description, value.GetBoolean())));
        }
        return result;
    }

    public static void Change(string key, string expected, string desired)
    {
        if (!Supported.ContainsKey(key) || expected is not ("0" or "1") || desired is not ("0" or "1"))
            throw new ArgumentException("Invalid memory management setting.");
        string script = "$ErrorActionPreference = 'Stop'; $old = Get-MMAgent; " +
            "if ($null -eq $old." + key + " -or [int]$old." + key + " -ne " + expected + ") { throw 'Memory feature changed' }; " +
            (desired == "1" ? "Enable-MMAgent -" : "Disable-MMAgent -") + key + " -ErrorAction Stop; " +
            "$new = Get-MMAgent; if ($null -eq $new." + key + " -or [int]$new." + key + " -ne " + desired + ") { throw 'Memory feature verification failed' };";
        _ = WindowsPowerShell.Run(script);
    }
}
