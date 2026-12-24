using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Munii;

internal sealed record ArchiveRecord(string Id, string JournalFolder, ChangeRecord Record);
internal sealed record ArchiveDocument(ArchiveRecord[] Records);
internal sealed record ArchiveItem(SettingEntry? Entry, ChangeRecord Record, string? Error);

internal static class RecoveryArchive
{
    public static IReadOnlyList<ArchiveItem> Preview(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > 16 * 1024 * 1024) throw new InvalidDataException("Recovery archive exceeds 16 MiB.");
        var archive = JsonSerializer.Deserialize<ArchiveDocument>(input) ?? throw new InvalidDataException("Invalid recovery archive.");
        if (archive.Records is null || archive.Records.Length > 2000) throw new InvalidDataException("Invalid recovery archive records.");
        var entries = SettingCatalog.All.Where(e => e.Setting is InputSetting or PowerPlan or RegistryDwordSetting)
            .ToDictionary(e => e.Id, StringComparer.Ordinal);
        var policies = WindowsPolicyCatalog.Discover().ToDictionary(p => p.Definition.Id, StringComparer.Ordinal);
        var plans = PowerPlan.Available();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<ArchiveItem>();
        foreach (var item in archive.Records)
        {
            if (item is null || item.Record is null || string.IsNullOrEmpty(item.Id) || !seen.Add(item.Id)) continue;
            var record = item.Record;
            SettingEntry? setting = null;
            try
            {
                if (item.Id != record.Id || record.Previous is not null || record.Original == record.Desired)
                    throw new InvalidDataException("Record identity or transition is invalid.");
                if (!entries.TryGetValue(item.Id, out setting))
                    setting = PowerEntry(item.Id, plans);
                if (setting is null || item.JournalFolder != setting.JournalFolder)
                    throw new InvalidOperationException("This archived setting is outside the currently supported import scope.");
                Validate(setting, record.Original, policies, plans);
                Validate(setting, record.Desired, policies, plans);
                if (setting.Journal(SettingCatalog.Root).Pending is not null)
                    throw new InvalidOperationException("A local recovery record already exists.");
                if (setting.Setting.Read() != record.Desired)
                    throw new InvalidOperationException("Live value differs from the archived applied value.");
                result.Add(new(setting, record, null));
            }
            catch (Exception error) { result.Add(new(setting, record, error.Message)); }
        }
        return result;
    }

    private static SettingEntry? PowerEntry(string id, IReadOnlyList<Plan> plans)
    {
        foreach (var definition in PowerPolicy.Definitions)
        {
            string prefix = definition.Id + "-";
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string suffix = id[prefix.Length..];
            if (suffix.Length != 39 || !Guid.TryParseExact(suffix[..36], "D", out var guid) ||
                suffix[36..] is not ("-ac" or "-dc") || !plans.Any(p => p.Id == guid.ToString("D"))) continue;
            bool battery = suffix.EndsWith("-dc", StringComparison.Ordinal);
            var policy = new PowerPolicy(guid, definition, battery);
            if (policy.Id != id) continue;
            return new(policy, definition.Name, definition.Category, definition.Description,
                Path.Combine("power-policies", id), definition.Source, "Advanced", "Documented Windows power plan policy.");
        }
        return null;
    }
    private static void Validate(SettingEntry entry, string value, IReadOnlyDictionary<string, PolicyState> policies, IReadOnlyList<Plan> plans)
    {
        if (entry.Setting is InputSetting input)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ||
                number < input.Minimum || number > input.Maximum || number.ToString(CultureInfo.InvariantCulture) != value)
                throw new InvalidDataException("Archived input value is unsupported.");
        }
        else if (entry.Setting is PowerPlan)
        {
            if (!plans.Any(plan => plan.Id == value)) throw new InvalidDataException("Archived plan is not installed.");
        }
        else if (entry.Setting is RegistryDwordSetting)
        {
            if (!policies.TryGetValue(entry.Id, out var policy) || policy.Unavailable is not null ||
                (value != policy.Enabled && value != policy.Disabled && value != RegistryDwordSetting.Missing))
                throw new InvalidDataException("Archived policy value is outside the verified installed template.");
        }
        else if (entry.Setting is PowerPolicy power)
            power.Validate(value);
        else throw new InvalidDataException("This setting cannot be imported.");
    }
}
