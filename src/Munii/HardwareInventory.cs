using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Munii;

internal sealed record InventoryCard(string Category, string Detail);

internal static class HardwareInventory
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PowerStatus
    {
        public byte AcLine, BatteryFlag, BatteryPercent, Saver;
        public uint RemainingSeconds, FullSeconds;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    public static PowerStatus? Power() => GetSystemPowerStatus(out var status) ? status : null;

    private static string PowerText()
    {
        var state = Power();
        if (state is null) return "Power status unavailable";
        var p = state.Value;
        string source = p.AcLine == 1 ? "Connected to AC" : p.AcLine == 0 ? "On battery" : "Unknown power source";
        if (p.BatteryFlag == 128) return source + " · no system battery reported";
        if (p.BatteryFlag == 255) return source + " · battery status unknown";
        return source + (p.BatteryPercent <= 100 ? $" · {p.BatteryPercent}% charge" : " · charge unavailable") +
            ((p.BatteryFlag & 8) != 0 ? " · charging" : "") +
            (p.Saver == 1 ? " · battery saver active" : "");
    }

    private static string Format(object? value) =>
        value is null || string.IsNullOrWhiteSpace(value.ToString()) ? "Unknown" : value.ToString()!.Trim();
    private static string Capacity(object? value) => ulong.TryParse(value?.ToString(), out var bytes) && bytes > 0
        ? $"{bytes / 1073741824d:N1} GB" : "Capacity unavailable";
    private static string Number(object? value, string unit) => uint.TryParse(value?.ToString(), out var number) && number > 0
        ? $"{number:N0} {unit}" : "Unknown";

    private static string Query(string query, Func<ManagementBaseObject, string> describe, string scope = @"root\cimv2")
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query, new EnumerationOptions
            {
                ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(3)
            });
            using var results = searcher.Get();
            var descriptions = new List<string>();
            foreach (ManagementBaseObject item in results)
            {
                using (item) descriptions.Add(describe(item));
            }
            return descriptions.Count > 0 ? string.Join("\n", descriptions.Distinct()) : "No devices reported";
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException)
        {
            return "Windows provider unavailable";
        }
    }

    private static string MemoryType(object? value) => uint.TryParse(value?.ToString(), out uint type)
        ? type switch { 24 => "DDR3", 26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5", _ => "Memory type unknown" }
        : "Memory type unknown";

    private static string Networks()
    {
        try
        {
            var items = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .Select(n => $"{n.Description} · {n.NetworkInterfaceType} · {n.OperationalStatus}" +
                    (n.Speed > 0 ? $" · {n.Speed / 1000000:N0} Mbps link" : ""));
            var result = string.Join("\n", items);
            return result.Length > 0 ? result : "No adapters reported";
        }
        catch (NetworkInformationException) { return "Network information unavailable"; }
    }

    public static IReadOnlyList<InventoryCard> Capture()
    {
        return [
            new("Computer", Query("SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem",
                item => $"{Format(item["Manufacturer"])} {Format(item["Model"])} · {Chassis(item["PCSystemType"])}") +
                $"\nOS architecture: {RuntimeInformation.OSArchitecture}"),
            new("Processor", Query("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, VirtualizationFirmwareEnabled FROM Win32_Processor",
                item => $"{Format(item["Name"])} ({Format(item["Manufacturer"])})\n{Number(item["NumberOfCores"], "cores")} · {Number(item["NumberOfLogicalProcessors"], "logical processors")}\nMaximum reported clock: {Number(item["MaxClockSpeed"], "MHz")}\nL2: {Number(item["L2CacheSize"], "KB")} · L3: {Number(item["L3CacheSize"], "KB")}\nFirmware virtualization: {Format(item["VirtualizationFirmwareEnabled"])}")),
            new("CPU topology", Topology()),
            new("Instruction support", ProcessorTopology.Instructions()),
            new("Memory modules", Query("SELECT DeviceLocator, Capacity, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory",
                item => $"{Format(item["DeviceLocator"])} · {Capacity(item["Capacity"])} · {MemoryType(item["SMBIOSMemoryType"])} · {Number(item["ConfiguredClockSpeed"], "MHz reported")}")),
            new("Motherboard", Query("SELECT Manufacturer, Product FROM Win32_BaseBoard",
                item => $"{Format(item["Manufacturer"])} {Format(item["Product"])}")),
            new("Graphics adapters", Graphics()),
            new("Physical storage", Query("SELECT Model, InterfaceType, Size FROM Win32_DiskDrive",
                item => $"{Format(item["Model"])} · {Capacity(item["Size"])} · {Format(item["InterfaceType"])}")),
            new("Network adapters", Networks()),
            new("Power source", PowerText()),
            new("Audio devices", Query("SELECT Name, Manufacturer FROM Win32_SoundDevice",
                item => $"{Format(item["Name"])} · {Format(item["Manufacturer"])}")),
            new("Input devices", Query("SELECT Name FROM Win32_Keyboard", item => Format(item["Name"])) + "\n" +
                Query("SELECT Name FROM Win32_PointingDevice", item => Format(item["Name"]))),
            new("USB controllers", Query("SELECT Name FROM Win32_USBController", item => Format(item["Name"])))
        ];
    }

    private static string Topology()
    {
        try { return ProcessorTopology.Read().Describe(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FormatException)
        { return "Native topology unavailable"; }
    }

    internal static string Graphics()
    {
        try
        {
            var adapters = GraphicsInventory.Read();
            if (adapters.Count > 0) return string.Join("\n\n", adapters.Select(adapter => adapter.Describe()));
        }
        catch (Exception e) when (e is COMException or EntryPointNotFoundException or DllNotFoundException) { }
        return Query("SELECT Name, AdapterCompatibility FROM Win32_VideoController",
            item => $"{Format(item["Name"])} · {Format(item["AdapterCompatibility"])} · video memory unavailable");
    }

    private static string Chassis(object? value) => uint.TryParse(value?.ToString(), out uint type)
        ? type switch { 1 => "Desktop", 2 => "Mobile", 3 => "Workstation", 4 => "Enterprise server", 5 => "SOHO server", 6 => "Appliance", 7 => "Performance server", 8 => "Slate", _ => "Form factor unknown" }
        : "Form factor unknown";
}
