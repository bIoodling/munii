using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Munii;

// Internal provider for fixed implementation scripts. Caller-controlled shell commands are never accepted by the helper.
internal static class WindowsPowerShell
{
    public static string Run(string script)
    {
        var path = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + script)) })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Could not start Windows PowerShell provider.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(20000))
        {
            process.Kill(true);
            throw new IOException("Windows PowerShell provider timed out.");
        }
        if (process.ExitCode != 0) throw new IOException("Windows PowerShell provider failed: " + errors.GetAwaiter().GetResult().Trim());
        return output.GetAwaiter().GetResult();
    }

}
