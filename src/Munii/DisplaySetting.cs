using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Munii;

internal sealed class DisplaySetting(string id, bool persistent = true) : ISetting
{
    public string Id => id;
    public static string Identifier(DisplayMonitor monitor) => monitor.Identity is null
        ? throw new InvalidOperationException("Display does not expose a unique monitor identity")
        : "display-mode-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(monitor.Identity.ToUpperInvariant())));

    public static bool IsIdentifier(string value) =>
        value.Length == 77 && value.StartsWith("display-mode-", StringComparison.Ordinal) &&
        value.AsSpan(13).ToString().All(Uri.IsHexDigit);

    internal DisplayMonitor Resolve()
    {
        if (!IsIdentifier(id)) throw new InvalidOperationException("Invalid monitor identity");
        var matches = DisplayEngine.Monitors().Where(m => m.Identity is not null && Identifier(m) == id).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidOperationException("The monitor is disconnected or its identity is ambiguous.");
    }

    public static string Encode(DisplayMode value) => JsonSerializer.Serialize(value);
    public static DisplayMode Decode(string value) =>
        JsonSerializer.Deserialize<DisplayMode>(value) ?? throw new InvalidOperationException("Invalid display mode");

    public string Read() => Encode(Resolve().Current);
    public string Registered() => Encode(DisplayEngine.Registered(Resolve().Device));
    public void Write(string value)
    {
        var monitor = Resolve();
        DisplayEngine.Set(monitor.Device, Decode(value), persistent);
    }
}
