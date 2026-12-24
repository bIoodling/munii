using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Munii;

internal enum ProfileProcessPriority { BelowNormal = 16384, Normal = 32, AboveNormal = 32768 }

internal sealed record ExecutableTarget(string Path, long Bytes, string Sha256);
internal sealed record ExecutableProfile(Guid Id, string Name, ExecutableTarget Target,
    ProfileProcessPriority? Priority, bool? DynamicBoost, uint? MemoryPriority, ulong? AffinityMask, ulong? SystemMask)
{
    public override string ToString() => Name;

    public void Validate()
    {
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(Name) || Name.Length > 80 || Target is null)
            throw new InvalidDataException("Invalid process profile identity.");
        string normalized = ProcessProfileEngine.ValidatePath(Target.Path);
        if (!string.Equals(normalized, Target.Path, StringComparison.OrdinalIgnoreCase) ||
            Target.Bytes <= 0 || Target.Sha256 is null || Target.Sha256.Length != 64 ||
            !Target.Sha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid executable fingerprint.");
        if (Priority is { } priority && !Enum.IsDefined(priority))
            throw new InvalidDataException("Unsupported scheduling priority.");
        if (MemoryPriority is < 1 or > 5)
            throw new InvalidDataException("Memory priority must be between 1 and 5.");
        if (AffinityMask is ulong mask && (mask == 0 || SystemMask is not ulong system || (mask & ~system) != 0))
            throw new InvalidDataException("Affinity must be a nonempty subset of the observed system processor mask.");
        if (Priority is null && DynamicBoost is null && MemoryPriority is null && AffinityMask is null)
            throw new InvalidDataException("Choose at least one process preference.");
    }

    public IEnumerable<(ProcessControl Control, string Desired)> Controls()
    {
        if (Priority is { } priority) yield return (ProcessControl.Priority, ((uint)priority).ToString(CultureInfo.InvariantCulture));
        if (DynamicBoost is bool boost) yield return (ProcessControl.Boost, boost ? "on" : "off");
        if (MemoryPriority is uint memory) yield return (ProcessControl.MemoryPriority, memory.ToString(CultureInfo.InvariantCulture));
        if (AffinityMask is ulong mask) yield return (ProcessControl.Affinity, mask.ToString("X", CultureInfo.InvariantCulture));
    }
}

internal static class ProcessProfileStore
{
    private static string DirectoryPath => Path.Combine(SettingCatalog.Root, "process-profiles");
    private static string FilePath(Guid id) => Path.Combine(DirectoryPath, id.ToString("N") + ".json");

    public static IReadOnlyList<ExecutableProfile> All()
    {
        if (!Directory.Exists(DirectoryPath)) return Array.Empty<ExecutableProfile>();
        var profiles = new List<ExecutableProfile>();
        foreach (string path in Directory.EnumerateFiles(DirectoryPath, "*.json"))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out Guid id)) continue;
            using var input = File.OpenRead(path);
            if (input.Length > 32 * 1024) throw new InvalidDataException("Process profile is unexpectedly large.");
            var profile = JsonSerializer.Deserialize<ExecutableProfile>(input)
                ?? throw new InvalidDataException("Invalid process profile.");
            profile.Validate();
            if (profile.Id != id) throw new InvalidDataException("Process profile identifier does not match its file.");
            profiles.Add(profile);
        }
        return profiles.OrderBy(p => p.Name).ToArray();
    }

    public static void Save(ExecutableProfile profile)
    {
        profile.Validate();
        Directory.CreateDirectory(DirectoryPath);
        using var guard = new FileStream(Path.Combine(DirectoryPath, "profiles.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        if (All().Any(p => p.Id != profile.Id && string.Equals(p.Target.Path, profile.Target.Path, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A profile for this executable path already exists. Edit that profile instead.");
        string path = FilePath(profile.Id);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, profile, new JsonSerializerOptions { WriteIndented = true });
                output.Flush(true);
            }
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void Delete(Guid id)
    {
        if (!Directory.Exists(DirectoryPath)) return;
        using var guard = new FileStream(Path.Combine(DirectoryPath, "profiles.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        File.Delete(FilePath(id));
    }
}

internal sealed record ExecutableCandidate(ProcessIdentity Identity, string Path)
{
    public override string ToString() => $"{Identity.Name} · PID {Identity.Pid} · {Path}";
}

internal sealed record ProfilePlanChange(SettingEntry Entry, string Expected, string Desired, ChangeRecord? Previous);
internal sealed record ProfileProcessPlan(ProcessIdentity Identity, IReadOnlyList<ProfilePlanChange> Changes, IReadOnlyList<string> Notes);
internal sealed record ExecutableProfilePreview(ExecutableProfile Profile, IReadOnlyList<ProfileProcessPlan> Processes);

internal static class ProcessProfileEngine
{
    private static readonly string[] ExcludedNames = [
        "munii", "munii-admin", "munii-controller", "System", "Registry", "Idle", "csrss", "wininit",
        "winlogon", "services", "lsass", "smss", "dwm", "explorer", "sihost", "taskhostw", "svchost",
        "audiodg", "spoolsv", "msmpeng", "MsSense", "NisSrv", "SecurityHealthService", "SecurityHealthSystray",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEService_x64", "vgc", "vgtray", "FACEITService"
    ];

    public static string ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 32760 || !Path.IsPathFullyQualified(path))
            throw new InvalidDataException("The executable must have a fully qualified local path.");
        string full = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(full);
        if (root is not { Length: 3 } || root[1] != ':' ||
            !string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only local executable paths are supported.");
        string windows = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;
        string munii = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory) + Path.DirectorySeparatorChar;
        if (full.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || full.StartsWith(munii, StringComparison.OrdinalIgnoreCase) ||
            ExcludedNames.Contains(Path.GetFileNameWithoutExtension(full), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("System, protected and munii component executables are excluded.");
        return full;
    }

    public static IReadOnlyList<ExecutableCandidate> Candidates(string? onlyFileName = null)
    {
        var results = new List<ExecutableCandidate>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    string name = process.ProcessName;
                    if (process.Id <= 4 || process.Id == Environment.ProcessId ||
                        ExcludedNames.Contains(name, StringComparer.OrdinalIgnoreCase) ||
                        (onlyFileName is not null && !string.Equals(name, onlyFileName, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    var identity = new ProcessIdentity(process.Id, process.StartTime.ToFileTimeUtc(), name);
                    string path = QueryPath(identity);
                    _ = new ProcessSetting(identity, ProcessControl.Priority).Read();
                    results.Add(new(identity, path));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or
                    NotSupportedException or ArgumentException or System.Security.SecurityException) { }
            }
        }
        return results.OrderBy(p => p.Identity.Name).ThenBy(p => p.Identity.Pid).ToArray();
    }

    public static (ExecutableTarget Target, ulong? SystemMask) Capture(ExecutableCandidate candidate, CancellationToken token = default)
    {
        string path = QueryPath(candidate.Identity);
        if (!string.Equals(path, candidate.Path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The process executable changed since selection.");
        _ = new ProcessSetting(candidate.Identity, ProcessControl.Priority).Read();
        ulong? mask = null;
        try { mask = new ProcessSetting(candidate.Identity, ProcessControl.Affinity).SystemMask(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        return (Fingerprint(path, token), mask);
    }

    private static ExecutableTarget Fingerprint(string path, CancellationToken token)
    {
        string normalized = ValidatePath(path);
        using var input = new FileStream(normalized, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            128 * 1024, FileOptions.SequentialScan);
        long length = input.Length;
        if (length <= 0) throw new InvalidDataException("Executable file is empty.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] block = new byte[128 * 1024];
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int read = input.Read(block, 0, block.Length);
            if (read == 0) break;
            hash.AppendData(block, 0, read);
        }
        if (input.Length != length) throw new InvalidOperationException("Executable size changed while fingerprinting.");
        return new ExecutableTarget(normalized, length, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private static void VerifyFile(ExecutableTarget target, CancellationToken token)
    {
        var current = Fingerprint(target.Path, token);
        if (current.Bytes != target.Bytes || !string.Equals(current.Sha256, target.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Executable fingerprint changed. Capture the updated file explicitly before applying preferences.");
    }

    private static string QueryPath(ProcessIdentity identity)
    {
        using var handle = OpenProcess(0x1000, false, identity.Pid);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!GetProcessTimes(handle, out long created, out _, out _, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if (created != identity.Created) throw new InvalidOperationException("The process exited or its identifier was reused.");
        var buffer = new StringBuilder(32768);
        uint size = (uint)buffer.Capacity;
        if (!QueryFullProcessImageName(handle, 0, buffer, ref size))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return ValidatePath(buffer.ToString());
    }

    public static IReadOnlyList<ExecutableCandidate> Matches(ExecutableProfile profile)
    {
        profile.Validate();
        return Candidates(Path.GetFileNameWithoutExtension(profile.Target.Path)).Where(candidate =>
            string.Equals(candidate.Path, profile.Target.Path, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public static ExecutableProfilePreview Preview(ExecutableProfile profile,
        IReadOnlyList<ExecutableCandidate>? candidates = null, CancellationToken token = default)
    {
        profile.Validate();
        VerifyFile(profile.Target, token);
        var matches = candidates ?? Matches(profile);
        var results = new List<ProfileProcessPlan>();
        foreach (var candidate in matches)
        {
            token.ThrowIfCancellationRequested();
            var changes = new List<ProfilePlanChange>();
            var notes = new List<string>();
            try
            {
                VerifyProcess(profile.Target, candidate.Identity);
                foreach (var (control, desired) in profile.Controls())
                {
                    try
                    {
                        var setting = new ProcessSetting(candidate.Identity, control);
                        if (control == ProcessControl.Affinity && setting.SystemMask() != profile.SystemMask)
                        {
                            notes.Add("Affinity: hardware processor mask differs from the captured profile.");
                            continue;
                        }
                        string current = setting.Read();
                        var entry = Entry(setting, candidate.Identity);
                        var previous = entry.Journal(SettingCatalog.Root).Pending;
                        if (previous is not null && (previous.Id != setting.Id || previous.Previous is not null || previous.Desired != current))
                        {
                            notes.Add(control + ": recovery conflict; resolve the prior change in Recovery.");
                            continue;
                        }
                        if (current == desired) { notes.Add(control + ": already matches."); continue; }
                        changes.Add(new ProfilePlanChange(entry, current, desired, previous));
                    }
                    catch (Exception e) { notes.Add(control + ": " + e.Message); }
                }
            }
            catch (Exception e) { notes.Add(e.Message); }
            results.Add(new ProfileProcessPlan(candidate.Identity, changes, notes));
        }
        return new ExecutableProfilePreview(profile, results);
    }

    private static void VerifyProcess(ExecutableTarget target, ProcessIdentity identity)
    {
        string path = QueryPath(identity);
        if (!string.Equals(path, target.Path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The running process no longer matches the captured executable path.");
        _ = new ProcessSetting(identity, ProcessControl.Priority).Read();
    }

    private static SettingEntry Entry(ProcessSetting setting, ProcessIdentity identity) =>
        new(setting, $"{identity.Name} · {setting.Control}", "Processes",
            "Process-lifetime preference, restored only for this verified process instance.",
            Path.Combine("process-recovery", setting.Id), "https://learn.microsoft.com/en-us/windows/win32/procthread/processes-and-threads",
            "Advanced", "Adjusts a supported Windows process scheduling or memory policy.");

    public static IReadOnlyList<string> Apply(ExecutableProfilePreview preview, CancellationToken token = default)
    {
        preview.Profile.Validate();
        VerifyFile(preview.Profile.Target, token);
        var outcomes = new List<string>();
        foreach (var process in preview.Processes)
        {
            token.ThrowIfCancellationRequested();
            if (process.Changes.Count == 0)
            {
                outcomes.Add($"PID {process.Identity.Pid}: no changes.");
                continue;
            }
            outcomes.Add(ApplyProcess(preview.Profile, process, token));
        }
        return outcomes;
    }

    private static string ApplyProcess(ExecutableProfile profile, ProfileProcessPlan process, CancellationToken token)
    {
        var completed = new List<ProfilePlanChange>();
        try
        {
            VerifyProcess(profile.Target, process.Identity);
            foreach (var change in process.Changes)
            {
                var setting = (ProcessSetting)change.Entry.Setting;
                if (setting.Control == ProcessControl.Affinity && setting.SystemMask() != profile.SystemMask)
                    throw new InvalidOperationException("Processor mask changed since preview.");
                if (setting.Read() != change.Expected || change.Entry.Journal(SettingCatalog.Root).Pending != change.Previous)
                    throw new InvalidOperationException("Process setting or recovery record changed since preview.");
            }
            foreach (var change in process.Changes)
            {
                token.ThrowIfCancellationRequested();
                VerifyProcess(profile.Target, process.Identity);
                var journal = change.Entry.Journal(SettingCatalog.Root);
                if (change.Previous is null) journal.Apply(change.Entry.Setting, change.Expected, change.Desired);
                else journal.Replace(change.Entry.Setting, change.Expected, change.Desired, change.Previous);
                completed.Add(change);
            }
            return $"PID {process.Identity.Pid}: {completed.Count} preference changes verified.";
        }
        catch (Exception e)
        {
            var failures = new List<string>();
            foreach (var change in completed.AsEnumerable().Reverse())
            {
                try
                {
                    var journal = change.Entry.Journal(SettingCatalog.Root);
                    if (change.Previous is null)
                        journal.Restore(change.Entry.Setting, new ChangeRecord(change.Entry.Id, change.Expected, change.Desired));
                    else if (change.Previous.Original == change.Desired)
                        journal.Apply(change.Entry.Setting, change.Desired, change.Expected);
                    else
                        journal.Replace(change.Entry.Setting, change.Desired, change.Expected,
                            new ChangeRecord(change.Entry.Id, change.Previous.Original, change.Desired));
                }
                catch (Exception rollback) { failures.Add(change.Entry.Name + ": " + rollback.Message); }
            }
            return $"PID {process.Identity.Pid}: {e.Message}" + (failures.Count == 0
                ? " Earlier completed changes restored." : " Recovery records retained: " + string.Join(" · ", failures));
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle handle, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, uint flags, StringBuilder path, ref uint size);
}
