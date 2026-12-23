using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Munii;

internal sealed record BrightnessMonitor(string Id, string Name, byte Current, IReadOnlyList<byte> Levels)
{
    public override string ToString() => Name;
}

internal sealed class BrightnessSetting(string id) : ISetting
{
    public string Id => id;
    private const string Scope = @"root\wmi";

    private static string Identity(string instance) =>
        "brightness-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instance.ToUpperInvariant())));

    public static bool IsIdentifier(string value) =>
        value.Length == 75 && value.StartsWith("brightness-", StringComparison.Ordinal) &&
        value.AsSpan(11).ToString().All(Uri.IsHexDigit);

    private static ManagementObjectSearcher Query(string text) => new(Scope, text, new EnumerationOptions
    {
        ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(3)
    });

    private static IReadOnlyList<BrightnessMonitor> Discover()
    {
        using var query = Query("SELECT Active, InstanceName, CurrentBrightness, Level FROM WmiMonitorBrightness");
        using var results = query.Get();
        var monitors = new List<BrightnessMonitor>();
        foreach (ManagementObject item in results)
        {
            using (item)
            {
                if (item["Active"] is not true || item["InstanceName"] is not string instance ||
                    item["CurrentBrightness"] is not byte current || item["Level"] is not byte[] levels) continue;
                var available = levels.Where(level => level <= 100).Distinct().OrderBy(level => level).ToArray();
                if (!available.Contains(current)) continue;
                // The WMI provider reports an instance identity rather than a reliable commercial name.
                monitors.Add(new(Identity(instance), "Brightness-capable display " + (monitors.Count + 1), current, available));
            }
        }
        return monitors;
    }

    public static IReadOnlyList<BrightnessMonitor> Available()
    {
        try { return Discover(); }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        { return Array.Empty<BrightnessMonitor>(); }
    }

    private BrightnessMonitor Resolve()
    {
        if (!IsIdentifier(id)) throw new InvalidOperationException("Invalid brightness monitor identity");
        var matches = Discover().Where(m => m.Id == id).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidOperationException("Brightness monitor is disconnected or unavailable");
    }

    public string Read() => Resolve().Current.ToString(CultureInfo.InvariantCulture);

    public void Write(string value)
    {
        byte desired = byte.Parse(value, CultureInfo.InvariantCulture);
        if (!Resolve().Levels.Contains(desired)) throw new InvalidOperationException("Brightness level is no longer supported");
        using var query = Query("SELECT Active, InstanceName FROM WmiMonitorBrightnessMethods");
        using var results = query.Get();
        bool found = false;
        foreach (ManagementObject method in results)
        {
            using (method)
            {
                if (method["Active"] is not true || method["InstanceName"] is not string instance || Identity(instance) != id)
                    continue;
                if (found) throw new InvalidOperationException("Ambiguous brightness provider");
                using var parameters = method.GetMethodParameters("WmiSetBrightness");
                parameters["Timeout"] = 0u;
                parameters["Brightness"] = desired;
                using var outcome = method.InvokeMethod("WmiSetBrightness", parameters, null);
                if (Convert.ToUInt32(outcome["ReturnValue"], CultureInfo.InvariantCulture) != 0)
                    throw new InvalidOperationException("Windows rejected the brightness value");
                found = true;
            }
        }
        if (!found) throw new InvalidOperationException("The brightness control method is unavailable");
        for (int i = 0; i < 10; i++)
        {
            if (Resolve().Current == desired) return;
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("Brightness change could not be verified");
    }
}
