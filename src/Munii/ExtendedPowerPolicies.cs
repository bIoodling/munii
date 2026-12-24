using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Munii;

internal static class ExtendedPowerPolicies
{
    private sealed record Candidate(string Alias, string Group, string Name, string Category, string Description, uint Min, uint Max, string Unit);
    private static readonly Candidate[] Candidates =
    [
        new("PERFINCTHRESHOLD", "SUB_PROCESSOR", "Performance increase threshold", "CPU", "Utilization threshold for moving to a higher performance state on non-autonomous systems.", 0, 100, "%"),
        new("PERFDECTHRESHOLD", "SUB_PROCESSOR", "Performance decrease threshold", "CPU", "Utilization threshold for reducing performance on non-autonomous systems.", 0, 100, "%"),
        new("PERFINCPOL", "SUB_PROCESSOR", "Performance increase policy", "CPU", "Selects the Windows performance-state increase algorithm: ideal, single, rocket or ideal aggressive.", 0, 3, "index"),
        new("PERFDECPOL", "SUB_PROCESSOR", "Performance decrease policy", "CPU", "Selects the Windows performance-state decrease algorithm: ideal, single or rocket.", 0, 2, "index"),
        new("PERFINCTIME", "SUB_PROCESSOR", "Performance increase interval", "CPU", "Minimum intervals between performance state increases.", 1, 100, "intervals"),
        new("PERFDECTIME", "SUB_PROCESSOR", "Performance decrease interval", "CPU", "Minimum intervals between performance state decreases.", 1, 100, "intervals"),
        new("PERFCHECK", "SUB_PROCESSOR", "Performance evaluation interval", "CPU", "Milliseconds between processor performance evaluations.", 1, 5000, "ms"),
        new("PERFAUTONOMOUS", "SUB_PROCESSOR", "Autonomous performance control", "CPU", "Allows capable hardware to select performance states autonomously.", 0, 1, "index"),
        new("PERFAUTONOMOUSWINDOW", "SUB_PROCESSOR", "Autonomous activity window", "CPU", "Hardware activity average window for autonomous performance control.", 0, 1270000000, "microseconds"),
        new("PERFBOOSTPOL", "SUB_PROCESSOR", "Processor boost preference", "CPU", "Preference for processor performance above nominal frequency on supported systems.", 0, 100, "%"),
        new("PROCFREQMAX", "SUB_PROCESSOR", "Maximum processor frequency", "CPU", "Limits processor frequency in MHz. Zero leaves the limit unset.", 0, 10000, "MHz"),
        new("CPINCREASETIME", "SUB_PROCESSOR", "Core unpark interval", "CPU", "Minimum time intervals before unparking additional cores.", 1, 100, "intervals"),
        new("CPDECREASETIME", "SUB_PROCESSOR", "Core park interval", "CPU", "Minimum time intervals before parking additional cores.", 1, 100, "intervals"),
        new("CPINCREASEPOL", "SUB_PROCESSOR", "Core unpark policy", "CPU", "Selects the algorithm used to increase unparked processor availability.", 0, 2, "index"),
        new("CPDECREASEPOL", "SUB_PROCESSOR", "Core park policy", "CPU", "Selects the algorithm used to decrease unparked processor availability.", 0, 2, "index"),
        new("CPHEADROOM", "SUB_PROCESSOR", "Core parking headroom", "CPU", "Utilization headroom used by the core parking algorithm.", 0, 100, "%"),
        new("CPDISTRIBUTION", "SUB_PROCESSOR", "Core parking distribution threshold", "CPU", "Threshold for distributing work across unparked processors.", 0, 100, "%"),
        new("IDLEPROMOTE", "SUB_PROCESSOR", "Processor idle promotion threshold", "CPU", "Threshold for entering a deeper processor idle state.", 0, 100, "%"),
        new("IDLEDEMOTE", "SUB_PROCESSOR", "Processor idle demotion threshold", "CPU", "Threshold for leaving a deeper processor idle state.", 0, 100, "%"),
        new("IDLECHECK", "SUB_PROCESSOR", "Processor idle evaluation interval", "CPU", "Interval between processor idle-state evaluations.", 1, 1000000, "microseconds"),
        new("SYSCOOLPOL", "SUB_PROCESSOR", "System cooling preference", "Thermal", "Requests passive or active cooling where the device supports this policy.", 0, 1, "index"),
        new("VIDEOADAPT", "SUB_VIDEO", "Adaptive display timeout", "Display", "Enables Windows to adapt its display idle timeout.", 0, 1, "index"),
        new("VIDEODIM", "SUB_VIDEO", "Display dim timeout", "Display", "Seconds before eligible displays dim while idle.", 0, 86400, "seconds"),
        new("VIDEODIMLEVEL", "SUB_VIDEO", "Dimmed display brightness", "Display", "Brightness target used when eligible displays are dimmed.", 0, 100, "%"),
        new("VIDEOIDLE", "SUB_VIDEO", "Display idle timeout", "Display", "Timeout before the display turns off.", 0, 86400, "seconds"),
        new("ADAPTBRIGHT", "SUB_VIDEO", "Adaptive brightness", "Display", "Enables sensor-based adaptive brightness on compatible displays.", 0, 1, "index"),
        new("HIBERNATEIDLE", "SUB_SLEEP", "Hibernate idle timeout", "Power", "Seconds before hibernation when available. Zero disables the timer.", 0, 86400, "seconds"),
        new("HYBRIDSLEEP", "SUB_SLEEP", "Hybrid sleep", "Power", "Saves state to disk when entering supported sleep modes.", 0, 1, "index"),
        new("DISKADAPT", "SUB_DISK", "Adaptive disk idle timeout", "Storage", "Allows adaptive disk idle power management where supported.", 0, 1, "index"),
        new("USBSELECTIVE", "SUB_USB", "USB selective suspend", "USB", "Allows selective suspension of idle supported USB ports.", 0, 1, "index"),
        new("LIDACTION", "SUB_BUTTONS", "Laptop lid action", "Power", "Action on lid closure: do nothing, sleep, hibernate or shut down.", 0, 3, "index"),
        new("PBUTTONACTION", "SUB_BUTTONS", "Power button action", "Power", "Action when the hardware power button is pressed.", 0, 3, "index"),
        new("SBUTTONACTION", "SUB_BUTTONS", "Sleep button action", "Power", "Action when the hardware sleep button is pressed.", 0, 3, "index")
    ];

    public static IReadOnlyList<PowerPolicyDefinition> Discover()
    {
        var result = new List<PowerPolicyDefinition>();
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/aliases")
                { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            if (process is null) return result;
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(5000) || process.ExitCode != 0) return result;
            var aliases = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in Regex.Matches(output, @"(?im)^\s*([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})\s+([A-Z0-9_]+)\s*$"))
                if (Guid.TryParse(match.Groups[1].Value, out var id)) aliases[match.Groups[2].Value] = id;
            foreach (var candidate in Candidates)
            {
                if (!aliases.TryGetValue(candidate.Group, out var group) || !aliases.TryGetValue(candidate.Alias, out var setting)) continue;
                result.Add(new("power-" + candidate.Alias.ToLowerInvariant(), candidate.Name, candidate.Category,
                    candidate.Description + " Hardware support may vary.", group, setting, candidate.Min, candidate.Max, candidate.Unit,
                    "https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/"));
            }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { }
        return result;
    }
}
