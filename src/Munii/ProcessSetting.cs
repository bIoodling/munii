using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Munii;

internal enum ProcessControl { Priority, Affinity, Boost, MemoryPriority }

internal sealed class ProcessSetting(ProcessIdentity identity, ProcessControl control) : ISetting
{
    private const uint Query = 0x0400 | 0x1000;
    private const uint WriteAccess = 0x0200;
    private static readonly string[] ProtectedNames = [
        "munii", "System", "Registry", "Idle", "csrss", "wininit", "winlogon", "services", "lsass",
        "smss", "dwm", "explorer", "sihost", "taskhostw", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "SearchApp", "SecurityHealthSystray", "MsMpEng", "audiodg", "svchost", "spoolsv"
    ];

    public string Id => $"process-{control.ToString().ToLowerInvariant()}-{identity.Pid}-{identity.Created}";
    public ProcessControl Control => control;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessCritical(SafeProcessHandle process, [MarshalAs(UnmanagedType.Bool)] out bool critical);
    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint desiredAccess, out SafeAccessTokenHandle token);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetPriorityClass(SafeProcessHandle process);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetPriorityClass(SafeProcessHandle process, uint priority);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessAffinityMask(SafeProcessHandle process, out nuint mask, out nuint systemMask);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessAffinityMask(SafeProcessHandle process, nuint mask);
    [DllImport("kernel32.dll")]
    private static extern ushort GetActiveProcessorGroupCount();
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessPriorityBoost(SafeProcessHandle process, [MarshalAs(UnmanagedType.Bool)] out bool disabled);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessPriorityBoost(SafeProcessHandle process, [MarshalAs(UnmanagedType.Bool)] bool disabled);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessInformation(SafeProcessHandle process, int informationClass, out uint data, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessInformation(SafeProcessHandle process, int informationClass, ref uint data, uint size);

    private static void Check(bool success)
    {
        if (!success) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    private SafeProcessHandle Open(bool write)
    {
        if (identity.Pid == Environment.ProcessId || identity.Pid <= 4)
            throw new InvalidOperationException("This process cannot be adjusted.");
        using var current = Process.GetProcessById(identity.Pid);
        if (ProtectedNames.Contains(current.ProcessName, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("System or protected process controls are disabled.");
        var handle = OpenProcess(Query | (write ? WriteAccess : 0), false, identity.Pid);
        try
        {
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            Check(GetProcessTimes(handle, out long created, out _, out _, out _));
            if (created != identity.Created) throw new InvalidOperationException("The process has exited or its ID was reused.");
            Check(IsProcessCritical(handle, out bool critical));
            if (critical) throw new InvalidOperationException("Critical processes are protected.");
            Check(OpenProcessToken(handle, 8, out var token));
            using (token)
            using (var owner = new WindowsIdentity(token.DangerousGetHandle()))
            using (var user = WindowsIdentity.GetCurrent())
            {
                if (owner.User is null || user.User is null || !owner.User.Equals(user.User))
                    throw new InvalidOperationException("Only processes owned by the current user can be adjusted.");
            }
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    public string Read()
    {
        using var handle = Open(false);
        switch (control)
        {
            case ProcessControl.Priority:
                uint priority = GetPriorityClass(handle);
                Check(priority != 0);
                if (priority is not (32 or 64 or 16384 or 32768))
                    throw new InvalidOperationException("Existing high or realtime priority is outside supported reversible controls.");
                return priority.ToString(CultureInfo.InvariantCulture);
            case ProcessControl.Affinity:
                EnsureSingleGroup();
                Check(GetProcessAffinityMask(handle, out var mask, out _));
                if (mask == 0) throw new InvalidOperationException("No process affinity mask reported");
                return ((ulong)mask).ToString("X", CultureInfo.InvariantCulture);
            case ProcessControl.Boost:
                Check(GetProcessPriorityBoost(handle, out bool disabled));
                return disabled ? "off" : "on";
            case ProcessControl.MemoryPriority:
                Check(GetProcessInformation(handle, 0, out uint memory, 4));
                return memory.ToString(CultureInfo.InvariantCulture);
            default: throw new InvalidOperationException("Unknown process control");
        }
    }

    public ulong SystemMask()
    {
        EnsureSingleGroup();
        using var handle = Open(false);
        Check(GetProcessAffinityMask(handle, out _, out nuint system));
        if (system == 0) throw new InvalidOperationException("No processor affinity mask reported");
        return (ulong)system;
    }

    private static void EnsureSingleGroup()
    {
        if (GetActiveProcessorGroupCount() != 1)
            throw new InvalidOperationException("Affinity control is unavailable across multiple processor groups.");
    }

    public void Write(string value)
    {
        using var handle = Open(true);
        switch (control)
        {
            case ProcessControl.Priority:
                uint priority = uint.Parse(value, CultureInfo.InvariantCulture);
                if (priority is not (32 or 64 or 16384 or 32768))
                    throw new InvalidOperationException("Unsupported process priority class");
                Check(SetPriorityClass(handle, priority));
                break;
            case ProcessControl.Affinity:
                EnsureSingleGroup();
                ulong mask = ulong.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                Check(GetProcessAffinityMask(handle, out _, out nuint system));
                if (mask == 0 || (mask & ~(ulong)system) != 0)
                    throw new InvalidOperationException("Select at least one available logical processor.");
                Check(SetProcessAffinityMask(handle, checked((nuint)mask)));
                break;
            case ProcessControl.Boost:
                if (value is not ("on" or "off")) throw new ArgumentException("Invalid boost state");
                Check(SetProcessPriorityBoost(handle, value == "off"));
                break;
            case ProcessControl.MemoryPriority:
                uint memory = uint.Parse(value, CultureInfo.InvariantCulture);
                if (memory < 1 || memory > 5) throw new ArgumentOutOfRangeException(nameof(value));
                Check(SetProcessInformation(handle, 0, ref memory, 4));
                break;
            default: throw new InvalidOperationException("Unknown process control");
        }
    }

    public static bool TryParse(string id, out ProcessSetting? setting)
    {
        setting = null;
        var parts = id.Split('-');
        if (parts.Length != 4 || parts[0] != "process" || !Enum.TryParse<ProcessControl>(parts[1], true, out var control) ||
            !Enum.IsDefined(control) || !int.TryParse(parts[2], out int pid) || !long.TryParse(parts[3], out long created))
            return false;
        var candidate = new ProcessSetting(new ProcessIdentity(pid, created, "Process"), control);
        if (candidate.Id != id) return false;
        setting = candidate;
        return true;
    }
}
