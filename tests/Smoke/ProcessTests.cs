using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Munii;

internal static class ProcessTests
{
    public static void Run()
    {
        var rows = ProcessInventory.Capture();
        if (!rows.Any(row => row.Pid == Environment.ProcessId) || rows.Any(row => row.Cpu is < 0 or > 100))
            throw new Exception("Process snapshot missing or invalid");
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c ping -n 60 127.0.0.1 > nul")
        {
            CreateNoWindow = true, UseShellExecute = false
        }) ?? throw new Exception("Could not start isolated test process");
        try
        {
            var identity = new ProcessIdentity(process.Id, process.StartTime.ToFileTimeUtc(), process.ProcessName);
            foreach (var control in Enum.GetValues<ProcessControl>())
            {
                var setting = new ProcessSetting(identity, control);
                string original = setting.Read();
                if (!ProcessSetting.TryParse(setting.Id, out var parsed) || parsed!.Read() != original)
                    throw new Exception("Process identity could not round-trip");
                string desired = control switch
                {
                    ProcessControl.Priority => original == "16384" ? "32" : "16384",
                    ProcessControl.Boost => original == "on" ? "off" : "on",
                    ProcessControl.MemoryPriority => original == "3" ? "4" : "3",
                    _ => AlternateAffinity(setting, original)
                };
                if (desired == original)
                {
                    Console.WriteLine("Skipped process affinity write: no alternate CPU mask");
                    continue;
                }
                var journal = new ChangeJournal(Path.Combine(root, setting.Id));
                journal.Apply(setting, original, desired);
                journal.Restore(setting);
                if (setting.Read() != original) throw new Exception("Process control did not restore");
                Console.WriteLine($"Passed isolated process {control} apply and restore");
            }
            var stale = new ProcessSetting(identity with { Created = identity.Created - 1 }, ProcessControl.Priority);
            try { stale.Read(); throw new Exception("Stale process identity accepted"); }
            catch (InvalidOperationException) { }
        }
        finally
        {
            if (!process.HasExited) process.Kill(true);
            process.WaitForExit();
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static string AlternateAffinity(ProcessSetting setting, string original)
    {
        ulong mask = setting.SystemMask();
        ulong current = ulong.Parse(original, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        ulong first = mask & (~mask + 1);
        return (first == current ? mask : first).ToString("X", CultureInfo.InvariantCulture);
    }
}
