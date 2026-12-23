using System;
using System.Globalization;
using Microsoft.Win32;

namespace Munii;

internal sealed class RegistryDwordSetting(string id, string keyPath, string valueName) : ISetting
{
    public string Id => id;
    public const string Missing = "missing";

    public static string Encode(uint value) => "dword:" + value.ToString(CultureInfo.InvariantCulture);

    public string Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, false);
        if (key is null || !Array.Exists(key.GetValueNames(), name => name.Equals(valueName, StringComparison.OrdinalIgnoreCase)))
            return Missing;
        if (key.GetValueKind(valueName) != RegistryValueKind.DWord || key.GetValue(valueName) is not int value)
            throw new InvalidOperationException("Existing value has an unexpected registry type; unchanged.");
        return Encode(unchecked((uint)value));
    }

    public void Write(string state)
    {
        // Check again before writing so an unexpected type is never silently overwritten.
        _ = Read();
        if (state == Missing)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(keyPath, true);
            existing?.DeleteValue(valueName, false);
            existing?.Flush();
            return;
        }
        if (!state.StartsWith("dword:", StringComparison.Ordinal) ||
            !uint.TryParse(state[6..], NumberStyles.None, CultureInfo.InvariantCulture, out uint value))
            throw new ArgumentException("Invalid DWORD state", nameof(state));
        using var key = Registry.CurrentUser.CreateSubKey(keyPath, true)
            ?? throw new InvalidOperationException("Could not open the registry policy key");
        key.SetValue(valueName, unchecked((int)value), RegistryValueKind.DWord);
        key.Flush();
    }

    public static string Display(string value) => value == Missing
        ? "Not configured"
        : value.StartsWith("dword:", StringComparison.Ordinal) ? value[6..] : value;
}
