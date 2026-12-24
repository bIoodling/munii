using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Munii;

internal sealed record UserTask(string Path, string Name, bool Enabled, string State);

internal sealed class ScheduledTaskSetting(string path, string name) : ICompareSetting
{
    public string Id => Convert.ToHexString(Encoding.UTF8.GetBytes(path + "\0" + name));

    private static bool Valid(string path, string name) => path.StartsWith('\\') && path.EndsWith('\\') &&
        !path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) && name.Length > 0 &&
        !name.Contains('\0') && !path.Contains('\0') && Encoding.UTF8.GetByteCount(path + "\0" + name) <= 100;

    private const string Filter = "$ErrorActionPreference = 'Stop'; " +
        "$sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value; " +
        "$tasks = @(Get-ScheduledTask | Where-Object { " +
        "$p = $_.Principal.UserId; $psid = ''; if ($p) { try { " +
        "if ($p -match '^S-1-') { $psid = $p } else { $psid = ([System.Security.Principal.NTAccount]$p).Translate([System.Security.Principal.SecurityIdentifier]).Value } " +
        "} catch {} }; $psid -eq $sid -and $_.TaskPath -notlike '\\Microsoft\\*' }); ";

    public static IReadOnlyList<UserTask> Discover()
    {
        string script = Filter + "$out = @($tasks | ForEach-Object { [pscustomobject]@{ Path = [string]$_.TaskPath; " +
            "Name = [string]$_.TaskName; Enabled = [bool]$_.Settings.Enabled; State = [string]$_.State } }); " +
            "ConvertTo-Json -InputObject $out -Compress";
        var tasks = JsonSerializer.Deserialize<UserTask[]>(WindowsPowerShell.Run(script)) ?? [];
        return tasks.Where(task => Valid(task.Path, task.Name)).OrderBy(task => task.Name).ToArray();
    }

    private string Selection()
    {
        if (!Valid(path, name)) throw new ArgumentException("Unsupported scheduled task identity.");
        static string Literal(string value) => "[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" +
            Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) + "'))";
        return Filter + "$path = " + Literal(path) + "; $name = " + Literal(name) +
            "; $t = @($tasks | Where-Object { $_.TaskPath -ceq $path -and $_.TaskName -ceq $name }); " +
            "if ($t.Count -ne 1) { throw 'Task is no longer available to this user' }; ";
    }

    public string Read()
    {
        var result = WindowsPowerShell.Run(Selection() + "[int][bool]$t[0].Settings.Enabled").Trim();
        return result is "0" or "1" ? result : throw new IOException("Task Scheduler returned an invalid state.");
    }
    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        if (expected is not ("0" or "1") || value is not ("0" or "1"))
            throw new ArgumentException("Unsupported scheduled task state.");
        string script = Selection() + "if ([int][bool]$t[0].Settings.Enabled -ne " + expected + ") { throw 'Task state changed' }; " +
            (value == "1" ? "Enable-ScheduledTask" : "Disable-ScheduledTask") + " -InputObject $t[0] -Confirm:$false | Out-Null";
        _ = WindowsPowerShell.Run(script);
    }
    public SettingEntry Entry() => new(this, name, "Scheduled tasks",
        "Enables or disables an existing scheduled task owned by the current user.",
        Path.Combine("task-recovery", Id), "https://learn.microsoft.com/en-us/powershell/module/scheduledtasks/disable-scheduledtask",
        "Advanced", "Controls scheduled background launches. The task itself is retained.");
    public static IEnumerable<SettingEntry> Saved()
    {
        var root = Path.Combine(SettingCatalog.Root, "task-recovery");
        if (!Directory.Exists(root)) yield break;
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            if (!File.Exists(Path.Combine(directory, "pending.json"))) continue;
            string id = Path.GetFileName(directory);
            if (id.Length is < 2 or > 200) continue;
            string[] parts;
            try { parts = new UTF8Encoding(false, true).GetString(Convert.FromHexString(id)).Split('\0'); }
            catch (Exception error) when (error is FormatException or ArgumentException) { continue; }
            if (parts.Length != 2 || !Valid(parts[0], parts[1])) continue;
            var setting = new ScheduledTaskSetting(parts[0], parts[1]);
            if (setting.Id == id) yield return setting.Entry();
        }
    }
}
