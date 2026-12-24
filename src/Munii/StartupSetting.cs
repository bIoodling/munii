using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Munii;

internal sealed class StartupSetting(string name) : ICompareSetting
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private sealed record Value(string Kind, string Command);
    public string Name => name;
    public string Id => Convert.ToHexString(Encoding.UTF8.GetBytes(name));
    public static IReadOnlyList<StartupSetting> Available()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return (key?.GetValueNames() ?? []).Where(n => n.Length > 0 && Encoding.UTF8.GetByteCount(n) <= 100)
            .Select(n => new StartupSetting(n)).Where(s => s.IsSupported()).ToArray();
    }
    public static bool TryParse(string id, out StartupSetting? setting)
    {
        setting = null;
        if (id.Length is < 2 or > 200) return false;
        try
        {
            var name = new UTF8Encoding(false, true).GetString(Convert.FromHexString(id));
            if (name.Length == 0 || name.Contains('\0')) return false;
            setting = new StartupSetting(name);
            return setting.Id == id;
        }
        catch (Exception e) when (e is FormatException or ArgumentException) { return false; }
    }
    private bool IsSupported()
    {
        try { return Read() != "absent"; }
        catch (InvalidOperationException) { return false; }
    }
    public string Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key is null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return "absent";
        var kind = key.GetValueKind(name);
        if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) ||
            key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string command)
            throw new InvalidOperationException("Unsupported startup value type.");
        return JsonSerializer.Serialize(new Value(kind.ToString(), command));
    }
    public static string Describe(string value) => value == "absent" ? "Disabled" :
        JsonSerializer.Deserialize<Value>(value)?.Command ?? "Unknown";
    public void Write(string value) => WriteExpected(Read(), value);
    public void WriteExpected(string expected, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (Read() != expected) throw new InvalidOperationException("Startup entry changed externally.");
        if (value == "absent") key.DeleteValue(name, false);
        else
        {
            var target = JsonSerializer.Deserialize<Value>(value) ?? throw new InvalidDataException("Invalid startup record.");
            if (!Enum.TryParse<RegistryValueKind>(target.Kind, out var kind) ||
                kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
                throw new InvalidDataException("Invalid startup value type.");
            key.SetValue(name, target.Command, kind);
        }
        key.Flush();
    }
    public SettingEntry Entry() => new(this, Name, "Startup",
        "Disable a current-user Run entry and restore its original command.", Path.Combine("startup-recovery", Id),
        "https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys",
        "Advanced", "Controls whether this application starts at user sign-in.");
    public static IEnumerable<SettingEntry> Saved()
    {
        var directory = Path.Combine(SettingCatalog.Root, "startup-recovery");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
            if (File.Exists(Path.Combine(path, "pending.json")) && TryParse(Path.GetFileName(path), out var setting) && setting is not null)
                yield return setting.Entry();
    }
}
