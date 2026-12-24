using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace Munii;

internal static class Program
{
    public static int Main(string[] args)
    {
        // Fixed operations only. No caller-controlled command lines or scripts.
        bool restorePoint = args.Length == 1 && args[0] == "--restore-point";
        bool pageFile = args.Length == 4 && args[0] == "--pagefile-size";
        bool memory = args.Length == 4 && args[0] == "--memory-feature";
        bool service = args.Length == 4 && args[0] == "--service-startup";
        Guid adapter = Guid.Empty;
        bool adapterProperty = args.Length == 5 && args[0] == "--adapter-property" && Guid.TryParseExact(args[1], "D", out adapter);
        if (!restorePoint && !adapterProperty && !service && !memory && !pageFile && (args.Length != 4 || args[0] != "--ipv4-dns" || !Guid.TryParseExact(args[1], "D", out adapter)))
            return 87;
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return 5;
        try
        {
            if (restorePoint) return RestorePoint();
            if (pageFile) { PageFileConfig.Change(args[1], args[2], args[3]); return 0; }
            if (memory) { MemoryAgent.Change(args[1], args[2], args[3]); return 0; }
            if (service) { ServiceStartup.Change(args[1], args[2], args[3]); return 0; }
            if (adapterProperty) { AdapterProperties.Change(adapter, args[2], args[3], args[4]); return 0; }
            if (DnsConfiguration.Normalize(args[2]) != args[2] || DnsConfiguration.Normalize(args[3]) != args[3])
                return 87;
            DnsConfiguration.Change(adapter, args[2], args[3]);
            return 0;
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 0 ? 1 : e.NativeErrorCode; }
        catch (ArgumentException) { return 87; }
        catch (Exception) { return 1; }
    }
    private static int RestorePoint()
    {
        const string script = "$ErrorActionPreference = 'Stop'; " +
            "$old = @(Get-ComputerRestorePoint | Select-Object -ExpandProperty SequenceNumber); " +
            "Checkpoint-Computer -Description 'munii tweaks' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; " +
            "$new = @(Get-ComputerRestorePoint | Where-Object { $_.Description -eq 'munii tweaks' -and $_.SequenceNumber -notin $old }); " +
            "if ($new.Count -eq 0) { exit 1 }; exit 0";
        string path = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", script })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start);
        if (process is null) return 1;
        process.WaitForExit();
        return process.ExitCode;
    }
}
