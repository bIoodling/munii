using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace Munii;

internal static class RestorePoint
{
    public static void Create()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "admin", "munii-admin.exe");
        if (!File.Exists(path)) throw new InvalidOperationException("The installed administration helper is missing.");
        using var user = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        var start = new ProcessStartInfo(path) { UseShellExecute = !elevated };
        if (!elevated) start.Verb = "runas";
        start.ArgumentList.Add("--restore-point");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the administration helper.");
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Windows could not verify a new restore point. System Protection, administrator permission, or Windows' restore-point frequency limit may be responsible.");
    }
}
