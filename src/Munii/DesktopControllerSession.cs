using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Munii;

internal sealed class DesktopControllerSession : IDisposable
{
    private Process? process;
    private EventWaitHandle? stop;
    private string? snapshot;
    private bool stopping;
    public bool Running => process is not null && !process.HasExited;
    public bool Stopping => stopping && Running;

    public void Start(uint slot, ControllerProfile profile)
    {
        if (Running) throw new InvalidOperationException("Stop the existing desktop mapping first.");
        Cleanup();
        profile.Validate();
        if (!profile.HasDesktopBindings) throw new InvalidOperationException("Select at least one desktop keyboard binding first.");
        string executable = Path.Combine(AppContext.BaseDirectory, "controller", "munii-controller.exe");
        if (!File.Exists(executable)) throw new InvalidOperationException("Desktop controller component is not installed.");
        var token = Guid.NewGuid().ToString("N");
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "munii", "controller-runtime");
        Directory.CreateDirectory(root);
        snapshot = Path.Combine(root, token + ".json");
        try
        {
            ControllerProfiles.Write(profile, snapshot);
            stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Local\\MuniiController-" + token);
            var start = new ProcessStartInfo(executable) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
            start.ArgumentList.Add(snapshot);
            start.ArgumentList.Add(slot.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(token);
            process = Process.Start(start) ?? throw new InvalidOperationException("Desktop controller could not start.");
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    public void Stop()
    {
        if (process is null) return;
        if (Running)
        {
            stopping = true;
            stop?.Set();
        }
        else Cleanup();
    }

    public string Status()
    {
        if (Running) return Stopping ? "Stopping…" : "Desktop runtime running. Stored launch configuration is active.";
        if (process is null) return "Desktop runtime stopped.";
        int code = process.ExitCode;
        Cleanup();
        return code == 0 ? "Desktop runtime stopped." : $"Desktop runtime exited (status {code}).";
    }

    private void Cleanup()
    {
        process?.Dispose();
        process = null;
        stop?.Dispose();
        stop = null;
        stopping = false;
        if (snapshot is not null)
        {
            try { File.Delete(snapshot); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            snapshot = null;
        }
    }

    public void Dispose()
    {
        Stop();
        if (Running) process!.WaitForExit(1000);
        Cleanup();
    }
}
