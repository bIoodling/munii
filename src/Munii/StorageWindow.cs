using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class StorageWindow : ModuleWindow
{
    public StorageWindow(Window owner) : base(owner, "Storage",
        "Inspect capacities, physical disk health and the storage options available on this system.")
    {
        Loaded += async (_, _) => await Run(Refresh);
    }

    private static string Capacity(ulong bytes) => $"{bytes / 1073741824d:N1} GiB";

    private async Task Refresh()
    {
        Cards.Children.Clear();
        var overview = Card("Storage management");
        Action(overview, "Refresh storage", Refresh);
        Action(overview, "Review temporary files", () => { new TempCleanupWindow(Owner).ShowDialog(); return Task.CompletedTask; });
        Action(overview, "Open Windows storage settings", () => { OpenSettings("ms-settings:storagesense"); return Task.CompletedTask; });
        Action(overview, "Open Optimize Drives", () =>
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dfrgui.exe")) { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            if (!drive.IsReady) continue;
            try
            {
                var panel = Card(drive.Name + "  " + drive.VolumeLabel);
                Detail(panel, $"{drive.DriveFormat} · {Capacity((ulong)drive.TotalFreeSpace)} free of {Capacity((ulong)drive.TotalSize)}");
                panel.Children.Add(new ProgressBar { Height = 12, Minimum = 0, Maximum = 100,
                    Value = drive.TotalSize > 0 ? (drive.TotalSize - drive.TotalFreeSpace) * 100d / drive.TotalSize : 0 });
            }
            catch (IOException e) { Detail(overview, e.Message); }
        }
        foreach (var disk in await Task.Run(PhysicalDisks))
        {
            var panel = Card(disk.Name);
            Detail(panel, disk.Details);
        }
        var reliability = Card("Drive reliability telemetry");
        foreach (var line in await Task.Run(Reliability)) Detail(reliability, line);
        var power = Card("Storage power policy");
        Detail(power, "Configure the disk idle timeout of the selected power plan. Device firmware and driver support determine the effect.");
        Action(power, "Configure power policies", () => { new PolicyWindow(Owner).ShowDialog(); return Task.CompletedTask; });
    }

    private static string[] Reliability()
    {
        var values = new List<string>();
        try
        {
            using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, Temperature, TemperatureMax, Wear, PowerOnHours, ReadErrorsTotal, WriteErrorsTotal FROM MSFT_StorageReliabilityCounter");
            using var rows = search.Get();
            foreach (ManagementObject row in rows)
            {
                using (row)
                {
                    string Show(string property, string unit) => row[property] is null ? "Unavailable" : $"{row[property]}{unit}";
                    values.Add($"Device {row["DeviceId"]}\nTemperature: {Show("Temperature", " °C")} · Max: {Show("TemperatureMax", " °C")} · Wear: {Show("Wear", "%")}\n" +
                        $"Power-on time: {Show("PowerOnHours", " h")} · Read errors: {Show("ReadErrorsTotal", "")} · Write errors: {Show("WriteErrorsTotal", "")}");
                }
            }
        }
        catch (Exception error) { values.Add("Reliability counters unavailable: " + error.Message); }
        if (values.Count == 0) values.Add("No driver-reported reliability counters.");
        return values.ToArray();
    }

    private sealed record Disk(string Name, string Details);
    private static Disk[] PhysicalDisks()
    {
        var values = new List<Disk>();
        try
        {
            using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT FriendlyName, MediaType, BusType, HealthStatus, Size FROM MSFT_PhysicalDisk");
            using var rows = search.Get();
            foreach (ManagementObject row in rows)
            {
                using (row)
                {
                    var media = Convert.ToInt32(row["MediaType"]) switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "Unspecified media" };
                    var bus = Convert.ToInt32(row["BusType"]) switch { 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 17 => "NVMe", _ => "Other bus" };
                    var health = Convert.ToInt32(row["HealthStatus"]) switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" };
                    values.Add(new Disk(row["FriendlyName"]?.ToString() ?? "Physical disk",
                        $"{media} · {bus} · {Capacity(Convert.ToUInt64(row["Size"]))} · Health: {health}"));
                }
            }
        }
        catch (Exception e) { values.Add(new Disk("Physical disk inventory unavailable", e.Message)); }
        if (values.Count == 0) values.Add(new Disk("Physical disks", "No readable disk records."));
        return values.ToArray();
    }
}
