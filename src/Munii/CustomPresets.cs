using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Munii;

internal sealed record CustomPresetValue(string Id, string Value);

internal sealed record CustomPresetDocument(string Format, string Name, IReadOnlyList<CustomPresetValue> Values);

internal sealed record StoredCustomPreset(Guid Id, CustomPresetDocument Document);

internal sealed record PresetSettingState(SettingEntry Entry, string? Current, ChangeRecord? Saved, string? Error);

internal sealed record PresetPreviewLine(PresetSettingState State, string Desired, string? Problem);

internal sealed record CustomPresetPreview(IReadOnlyList<PresetPreviewLine> Lines, IReadOnlyList<Plan> Plans)
{
    public bool CanApply => Lines.Any(p => p.State.Current != p.Desired) && Lines.All(p => p.Problem is null);

    public IReadOnlyList<PendingChange> Changes => Lines.Where(p => p.Problem is null && p.State.Current != p.Desired)
        .Select(p => new PendingChange(p.State.Entry, p.State.Current!, p.Desired)).ToArray();
}

internal static class CustomPresets
{
    private const int MaximumBytes = 64 * 1024;
    private const string Format = "munii-custom-preset";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    private static string DirectoryPath => Path.Combine(SettingCatalog.Root, "custom-presets");

    // Shared journal identities match the dedicated Windows settings panels.
    // Import never accepts paths, device identifiers or registry instructions.
    public static IReadOnlyList<SettingEntry> Entries =>
        new[] { new SettingEntry(new PowerPlan(), "Active power plan", "Power",
            "Activate an installed Windows power plan.",
            "power-recovery", "https://learn.microsoft.com/en-us/windows/win32/power/managing-power-schemes",
            "Advanced", "Controls the system-wide energy and performance tradeoff.") }
        .Concat(InputSetting.All.Select(s => Entry(s, "Keyboard and mouse")))
        .Concat(InputSetting.Desktop.Select(s => Entry(s, "Desktop effects"))).ToArray();

    private static SettingEntry Entry(InputSetting setting, string category) =>
        new(setting, setting.Name, category, setting.Description, setting.Id,
            "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow",
            "Safe", "Changes native user interface behavior.");

    public static CustomPresetDocument Create(string name, IEnumerable<CustomPresetValue> values)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (name.Length is 0 or > 80 || name.Any(char.IsControl))
            throw new InvalidDataException("Enter a preset name of 1–80 printable characters.");
        var entries = Entries.ToDictionary(e => e.Id, StringComparer.Ordinal);
        var result = new List<CustomPresetValue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in values)
        {
            if (item is null || item.Id is null || item.Value is null || !entries.TryGetValue(item.Id, out var entry))
                throw new InvalidDataException("The preset contains an unsupported setting.");
            if (!seen.Add(item.Id)) throw new InvalidDataException("The preset contains a duplicate setting.");
            result.Add(new(item.Id, Normalize(entry, item.Value)));
        }
        if (result.Count == 0) throw new InvalidDataException("Select at least one setting to save.");
        return new(Format, name, result);
    }

    private static string Normalize(SettingEntry entry, string value)
    {
        if (entry.Setting is InputSetting input)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int numeric) ||
                numeric < input.Minimum || numeric > input.Maximum)
                throw new InvalidDataException($"{entry.Name} must be between {input.Minimum} and {input.Maximum}.");
            return numeric.ToString(CultureInfo.InvariantCulture);
        }
        if (entry.Setting is PowerPlan && Guid.TryParseExact(value, "D", out var plan))
            return plan.ToString("D");
        throw new InvalidDataException("Invalid preset setting value.");
    }

    public static CustomPresetDocument Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("Preset file is too large.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        if (buffer.Length > MaximumBytes) throw new InvalidDataException("Preset file is too large.");
        // Strict object shapes and single occurrences: ambiguous imports are rejected.
        using var json = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        var root = json.RootElement;
        ValidateProperties(root, "format", "name", "values");
        if (ReadString(root, "format") != Format) throw new InvalidDataException("Unrecognized preset format.");
        var array = root.GetProperty("values");
        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > Entries.Count)
            throw new InvalidDataException("Invalid preset settings list.");
        var values = new List<CustomPresetValue>();
        foreach (var item in array.EnumerateArray())
        {
            ValidateProperties(item, "id", "value");
            values.Add(new(ReadString(item, "id"), ReadString(item, "value")));
        }
        return Create(ReadString(root, "name"), values);
    }

    private static void ValidateProperties(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid preset object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!names.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name))
                throw new InvalidDataException("Unexpected or duplicate preset property.");
        if (seen.Count != names.Length) throw new InvalidDataException("Preset fields are missing.");
    }

    private static string ReadString(JsonElement element, string property)
    {
        var value = element.GetProperty(property);
        return value.ValueKind == JsonValueKind.String ? value.GetString()! :
            throw new InvalidDataException("Preset field must contain text.");
    }

    private static FileStream Lock(string filename)
    {
        Directory.CreateDirectory(DirectoryPath);
        return new FileStream(Path.Combine(DirectoryPath, filename),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public static IReadOnlyList<StoredCustomPreset> List()
    {
        using var guard = Lock("library.lock");
        var documents = new List<StoredCustomPreset>();
        foreach (var filename in Directory.EnumerateFiles(DirectoryPath, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(filename), "N", out var id)) continue;
            try { documents.Add(new(id, Read(filename))); }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is JsonException || e is ArgumentException) { }
        }
        return documents.OrderBy(p => p.Document.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static StoredCustomPreset Save(CustomPresetDocument document, StoredCustomPreset? previous = null)
    {
        using var guard = Lock("library.lock");
        var validated = Create(document.Name, document.Values);
        var key = previous?.Id ?? Guid.NewGuid();
        string path = Path.Combine(DirectoryPath, key.ToString("N") + ".json");
        if (previous is not null)
        {
            var onDisk = Read(path);
            if (onDisk.Name != previous.Document.Name || !onDisk.Values.SequenceEqual(previous.Document.Values))
                throw new InvalidOperationException("The saved preset was changed elsewhere. Reload it or save as new.");
        }
        Write(path, validated, previous is not null);
        return new(key, validated);
    }

    public static void Export(string path, CustomPresetDocument document) => Write(path,
        Create(document.Name, document.Values), true);

    private static void Write(string path, CustomPresetDocument document, bool overwrite)
    {
        string fullPath = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, document, JsonOptions);
                output.Flush(true);
            }
            File.Move(temporary, fullPath, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static IReadOnlyList<Plan> AvailablePlans()
    {
        try { return PowerPlan.Available(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or UnauthorizedAccessException) { return []; }
    }

    public static IReadOnlyList<PresetSettingState> Inspect()
    {
        return Entries.Select(entry =>
        {
            string? current = null;
            ChangeRecord? saved = null;
            try
            {
                current = entry.Setting.Read();
                // A state outside the supported domain cannot be reliably restored.
                _ = Normalize(entry, current);
                saved = entry.Journal(SettingCatalog.Root).Pending;
                return new PresetSettingState(entry, current, saved, null);
            }
            catch (Exception e) { return new PresetSettingState(entry, current, saved, e.Message); }
        }).ToArray();
    }

    public static CustomPresetPreview Preview(CustomPresetDocument document)
    {
        var validated = Create(document.Name, document.Values);
        var states = Inspect().ToDictionary(e => e.Entry.Id, StringComparer.Ordinal);
        var plans = AvailablePlans();
        return new(validated.Values.Select(value =>
        {
            var state = states[value.Id];
            string? problem = state.Error;
            if (problem is null && state.Entry.Setting is PowerPlan && !plans.Any(p => p.Id == value.Value))
                problem = "The requested plan is not installed on this computer.";
            if (problem is null && state.Current != value.Value && state.Saved is not null)
                problem = "Restore the existing saved setting before applying a different value.";
            return new PresetPreviewLine(state, value.Value, problem);
        }).ToArray(), plans);
    }

    public static BatchOutcome Apply(CustomPresetDocument document, CustomPresetPreview preview)
    {
        using var guard = Lock("apply.lock");
        var current = Preview(document);
        if (current.Lines.Count != preview.Lines.Count ||
            !current.Lines.Zip(preview.Lines).All(pair => pair.First.State.Entry.Id == pair.Second.State.Entry.Id &&
                pair.First.State.Current == pair.Second.State.Current && pair.First.State.Saved == pair.Second.State.Saved &&
                pair.First.Desired == pair.Second.Desired && pair.First.Problem == pair.Second.Problem))
            return new(false, 0, "One or more settings changed since preview. Refresh and review the preset again.");

        if (!current.CanApply)
            return new(false, 0, "No applicable changes. Review compatibility and existing restoration records.");

        return new BatchChanges(SettingCatalog.Root).Apply(current.Changes);
    }

    public static IReadOnlyList<RecoveryOutcome> Restore(CustomPresetDocument document)
    {
        using var guard = Lock("apply.lock");
        var validated = Create(document.Name, document.Values);
        var selected = validated.Values.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var service = new RecoveryService(SettingCatalog.Root,
            Entries.Where(e => selected.Contains(e.Id)).ToArray());
        var state = service.Inspect();
        var result = service.Restore(state.Where(s => s.CanRestore)).ToList();
        result.AddRange(state.Where(s => !s.CanRestore && (s.Record is not null || s.Error is not null))
            .Select(s => new RecoveryOutcome(s.Entry.Name, false, s.State)));
        return result;
    }
}
