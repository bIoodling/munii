using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Munii;

internal sealed record ScalingControl(string Id, string Name, uint Current, IReadOnlyList<uint> Options);
internal sealed class ScalingSetting(string id, bool persistent = true) : ICompareSetting
{
    private const string Prefix = "display-scaling-";
    public string Id => id;
    public static bool IsIdentifier(string value) => value.StartsWith(Prefix, StringComparison.Ordinal) &&
        value.Length == Prefix.Length + 64 && value.AsSpan(Prefix.Length).ToString().All(Uri.IsHexDigit);
    private static string Identifier(DisplayMonitor monitor) => Prefix + DisplaySetting.Identifier(monitor)["display-mode-".Length..];
    private DisplayMonitor Resolve() =>
        IsIdentifier(id) ? new DisplaySetting("display-mode-" + id[Prefix.Length..]).Resolve() :
            throw new InvalidOperationException("Invalid scaling target identifier.");

    private static bool ValidLevel(uint value) => value is 2 or 3 or 4;
    private static uint Level(string value) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out uint level) &&
        ValidLevel(level) ? level : throw new InvalidOperationException("Unsupported scaling transformation.");

    private static (DisplayPaths.Configuration Config, int Index) Capture(DisplayMonitor monitor, bool database = false)
    {
        var config = DisplayPaths.Capture(database);
        if (config.Paths.Length != 1)
            throw new InvalidOperationException("Persistent scaling tests currently require one active display path.");
        return (config, DisplayPaths.UniquePath(config, monitor));
    }

    private static uint Current(DisplayMonitor monitor, bool database = false)
    {
        var state = Capture(monitor, database);
        return state.Config.Paths[state.Index].Target.Scaling;
    }

    public string Read() => Current(Resolve()).ToString(CultureInfo.InvariantCulture);
    public string Registered() => Current(Resolve(), true).ToString(CultureInfo.InvariantCulture);
    public void WriteExpected(string expected, string value) => Update(expected, value);
    public void Write(string value) => Update(null, value);

    private void Update(string? expected, string value)
    {
        uint desired = Level(value);
        var monitor = Resolve();
        if (monitor.Current != DisplayEngine.Registered(monitor.Device))
            throw new InvalidOperationException("Current desktop mode differs from the saved mode. Finish that trial first.");
        var state = Capture(monitor);
        uint original = state.Config.Paths[state.Index].Target.Scaling;
        if (!ValidLevel(original) || expected is not null && original.ToString(CultureInfo.InvariantCulture) != expected)
            throw new InvalidOperationException("Display scaling changed externally or the original scaling cannot be restored.");
        DisplayPaths.Change(state.Config, state.Index, desired, validate: true);
        try
        {
            DisplayPaths.Change(state.Config, state.Index, desired, validate: false, persistent);
            if (Read() != value || persistent && Registered() != value)
                throw new InvalidOperationException("The Windows display path did not retain the selected scaling.");
        }
        catch
        {
            // Do not leave an unexpected normalized scaling active. The outer
            // independent trial also restores the registered original on a
            // failed persistence attempt.
            var current = Current(monitor);
            if (current != original && current != desired)
                DisplayPaths.Change(state.Config, state.Index, original, validate: false);
            throw;
        }
    }

    public static ScalingControl? Available(DisplayMonitor monitor)
    {
        if (monitor.Identity is null || monitor.Current != DisplayEngine.Registered(monitor.Device)) return null;
        var state = Capture(monitor);
        uint original = state.Config.Paths[state.Index].Target.Scaling;
        if (!ValidLevel(original) || Current(monitor, true) != original || !DisplayPaths.DifferentModes(state.Config, state.Index))
            return null;
        var options = new List<uint>();
        foreach (uint desired in new uint[] { 2, 3, 4 })
        {
            if (desired == original) continue;
            try { DisplayPaths.Change(state.Config, state.Index, desired, validate: true); options.Add(desired); }
            catch (Win32Exception) { }
        }
        return options.Count == 0 ? null : new(Identifier(monitor), monitor.Name, original, options);
    }

    public void ValidateTrial(string original, string desired)
    {
        var option = Available(Resolve()) ?? throw new InvalidOperationException("No compatible scaling transformation is available.");
        if (option.Current != Level(original) || !option.Options.Contains(Level(desired)))
            throw new InvalidOperationException("The scaling choice has changed or is unsupported.");
    }

    public static IEnumerable<SettingEntry> Saved()
    {
        string directory = Path.Combine(SettingCatalog.Root, "display-recovery");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateDirectories(directory))
        {
            string name = Path.GetFileName(path);
            if (IsIdentifier(name) && File.Exists(Path.Combine(path, "pending.json")))
                yield return new(new ScalingSetting(name), "Display path scaling", "Display", "Restores the identified monitor's previous path scaling.",
                    Path.Combine("display-recovery", name), "https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ne-wingdi-displayconfig_scaling",
                    "Advanced", "Changes the driver-supported Windows display path transformation.");
        }
    }
}
