using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record ProcessorIdentity(string Name, string Vendor, uint? MaximumMhz);
internal sealed record ProcessorPowerReading(uint Processor, uint MaximumMhz, uint CurrentMhz, uint LimitMhz);
internal sealed record ThermalReading(string Zone, double Celsius, double? PassiveTrip, double? CriticalTrip);
internal sealed record BatteryReading(string Name, uint? Design, uint? Full, uint? Remaining, uint? Voltage,
    uint? ChargeRate, uint? DischargeRate, uint? Cycles, bool? Relative, bool Charging, bool Discharging);

internal sealed record CpuPowerSnapshot(IReadOnlyList<ProcessorIdentity> Processors, CpuTopology? Topology,
    HardwareInventory.PowerStatus? Power, IReadOnlyList<ProcessorPowerReading> Clocks,
    IReadOnlyList<ThermalReading> Thermal, IReadOnlyList<BatteryReading> Batteries,
    string? Chassis, string ActivePlan, IReadOnlyList<Plan> Plans)
{
    public bool HasBattery => (Power is { } p && p.BatteryFlag != 255 && (p.BatteryFlag & 128) == 0) || Batteries.Count > 0;
    public bool IsMobile => HasBattery || Chassis is "Mobile" or "Slate";
    public bool Hybrid => Topology?.Heterogeneous == true;
    public bool X3d => Processors.Any(p => p.Vendor.Contains("AMD", StringComparison.OrdinalIgnoreCase) &&
        p.Name.Contains("X3D", StringComparison.OrdinalIgnoreCase));
}

internal static class CpuPowerDiagnostics
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePowerReading
    {
        public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdleState, CurrentIdleState;
    }

    public static CpuPowerSnapshot Read()
    {
        var processors = Query(@"root\cimv2", "Win32_Processor")
            .Select(p => new ProcessorIdentity(Text(p, "Name") ?? "Processor", Text(p, "Manufacturer") ?? "Unknown",
                Number(p, "MaxClockSpeed"))).ToArray();
        var type = Query(@"root\cimv2", "Win32_ComputerSystem").FirstOrDefault();
        string? chassis = type is null ? null : Number(type, "PCSystemType") switch
        {
            1 => "Desktop", 2 => "Mobile", 3 => "Workstation", 4 => "Server", 7 => "Performance server", 8 => "Slate", _ => null
        };
        CpuTopology? topology = null;
        try { topology = ProcessorTopology.Read(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FormatException) { }
        var power = HardwareInventory.Power();
        var batteries = power is { } p && p.BatteryFlag != 255 && (p.BatteryFlag & 128) != 0
            ? Array.Empty<BatteryReading>() : Batteries();
        IReadOnlyList<Plan> plans = Array.Empty<Plan>();
        string active = "";
        try { plans = PowerPlan.Available(); active = new PowerPlan().Read(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { }
        return new CpuPowerSnapshot(processors, topology, power, Clocks(), ThermalZones(), batteries, chassis, active, plans);
    }

    public static IReadOnlyList<ProcessorPowerReading> Clocks()
    {
        uint count = GetActiveProcessorCount(0xffff);
        if (count is 0 or > 4096) return Array.Empty<ProcessorPowerReading>();
        var native = new NativePowerReading[count];
        uint size = checked((uint)(Marshal.SizeOf<NativePowerReading>() * native.Length));
        if (CallNtPowerInformation(11, IntPtr.Zero, 0, native, size) != 0) return Array.Empty<ProcessorPowerReading>();
        return native.Where(p => p.MaxMhz is > 0 and < 20000 && p.CurrentMhz < 20000)
            .Select(p => new ProcessorPowerReading(p.Number, p.MaxMhz, p.CurrentMhz, p.MhzLimit)).ToArray();
    }

    public static IReadOnlyList<ThermalReading> ThermalZones()
    {
        var result = new List<ThermalReading>();
        foreach (var row in Query(@"root\wmi", "MSAcpi_ThermalZoneTemperature"))
        {
            if (Temperature(row, "CurrentTemperature") is not double temperature) continue;
            string zone = Text(row, "InstanceName") ?? $"Thermal zone {result.Count + 1}";
            result.Add(new(zone, temperature, Temperature(row, "PassiveTripPoint"), Temperature(row, "CriticalTripPoint")));
        }
        return result;
    }

    private static double? Temperature(Dictionary<string, object?> row, string name)
    {
        if (Number(row, name) is not uint raw) return null;
        double value = raw / 10d - 273.15;
        return value is >= -40 and <= 180 ? value : null;
    }

    private static BatteryReading[] Batteries()
    {
        var statics = Query(@"root\wmi", "BatteryStaticData");
        var capacity = Query(@"root\wmi", "BatteryFullChargedCapacity");
        var status = Query(@"root\wmi", "BatteryStatus");
        var cycle = Query(@"root\wmi", "BatteryCycleCount");
        var identities = statics.Concat(capacity).Concat(status).Concat(cycle)
            .Select(r => Text(r, "InstanceName")).Where(n => n is not null).Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var result = new List<BatteryReading>();
        foreach (string id in identities)
        {
            var a = Find(statics, id);
            var b = Find(capacity, id);
            var c = Find(status, id);
            var d = Find(cycle, id);
            uint? caps = Number(a, "Capabilities");
            result.Add(new BatteryReading(Text(a, "DeviceName") ?? $"Battery {result.Count + 1}",
                Number(a, "DesignedCapacity"), Number(b, "FullChargedCapacity"), Number(c, "RemainingCapacity"),
                Number(c, "Voltage"), Number(c, "ChargeRate"), Number(c, "DischargeRate"), Number(d, "CycleCount"),
                caps is null ? null : (caps.Value & 0x40000000) != 0,
                Flag(c, "Charging"), Flag(c, "Discharging")));
        }
        return result.ToArray();

        static Dictionary<string, object?> Find(IReadOnlyList<Dictionary<string, object?>> source, string id) =>
            source.FirstOrDefault(r => string.Equals(Text(r, "InstanceName"), id, StringComparison.OrdinalIgnoreCase))
            ?? new Dictionary<string, object?>();
    }

    private static bool Flag(Dictionary<string, object?> row, string name) =>
        row.TryGetValue(name, out var value) && value is true;

    private static uint? Number(Dictionary<string, object?> row, string name) =>
        row.TryGetValue(name, out var value) && uint.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out uint number) && number != uint.MaxValue
            ? number : null;

    private static string? Text(Dictionary<string, object?> row, string name) =>
        row.TryGetValue(name, out var value) && value is string s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static IReadOnlyList<Dictionary<string, object?>> Query(string scope, string className)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, "SELECT * FROM " + className, new EnumerationOptions
            {
                ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(3)
            });
            using var collection = searcher.Get();
            var rows = new List<Dictionary<string, object?>>();
            foreach (ManagementBaseObject item in collection)
            {
                using (item)
                {
                    var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (PropertyData property in item.Properties)
                        if (property.Value is not null) row[property.Name] = property.Value;
                    rows.Add(row);
                }
            }
            return rows;
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            return Array.Empty<Dictionary<string, object?>>();
        }
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);
    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int level, IntPtr input, uint inputSize,
        [Out] NativePowerReading[] output, uint outputSize);
}
