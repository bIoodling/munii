using System;
using System.IO;
using System.Text.Json;

namespace Munii;

internal interface ISetting
{
    string Id { get; }
    string Read();
    void Write(string value);
}

internal interface ICompareSetting : ISetting
{
    void WriteExpected(string expected, string value);
}

internal sealed record ChangeRecord(string Id, string Original, string Desired, string? Previous = null);

internal sealed class ChangeJournal(string directory)
{
    public ChangeRecord? Pending
    {
        get
        {
            using var guard = Lock();
            return Read();
        }
    }

    private string Pathname => Path.Combine(directory, "pending.json");

    private FileStream Lock()
    {
        Directory.CreateDirectory(directory);
        return new FileStream(Path.Combine(directory, "journal.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private ChangeRecord? Read() => File.Exists(Pathname)
        ? JsonSerializer.Deserialize<ChangeRecord>(File.ReadAllText(Pathname))
            ?? throw new InvalidDataException("Invalid restoration record")
        : null;

    private void Save(ChangeRecord record, bool replace = false)
    {
        var temporary = Pathname + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, record);
            file.Flush(true);
        }
        File.Move(temporary, Pathname, replace);
    }

    public void Import(ISetting setting, ChangeRecord record)
    {
        using var guard = Lock();
        if (Read() is not null) throw new InvalidOperationException("A recovery record already exists for this setting.");
        if (record.Id != setting.Id || record.Previous is not null || record.Original == record.Desired)
            throw new InvalidDataException("Invalid or interrupted recovery record.");
        if (setting.Read() != record.Desired)
            throw new InvalidOperationException("The live setting no longer matches the archived applied value.");
        Save(record);
    }

    public void Apply(ISetting setting, string expected, string desired)
    {
        using var guard = Lock();
        if (Read() is not null)
            throw new InvalidOperationException("Restore the existing change first");
        if (setting.Read() != expected)
            throw new InvalidOperationException("The setting changed since preview. Refresh and try again.");
        if (expected == desired) return;
        var record = new ChangeRecord(setting.Id, expected, desired);
        Save(record);
        try
        {
            WriteExpected(setting, expected, desired);
            Verify(setting, desired);
        }
        catch
        {
            RestoreCore(setting, record);
            throw;
        }
    }

    public bool Trial(ISetting temporary, ISetting permanent, string expected, string desired, Func<bool> confirm)
    {
        using var guard = Lock();
        if (temporary.Id != permanent.Id || Read() is not null)
            throw new InvalidOperationException("Restore the existing change before testing another mode.");
        if (temporary.Read() != expected || permanent.Read() != expected || expected == desired)
            throw new InvalidOperationException("The display mode changed or the requested mode is already active.");
        var record = new ChangeRecord(temporary.Id, expected, desired);
        Save(record);
        bool persisting = false;
        try
        {
            temporary.Write(desired);
            Verify(temporary, desired);
            if (!confirm())
            {
                RestoreCore(temporary, record);
                return false;
            }
            Verify(temporary, desired);
            persisting = true;
            permanent.Write(desired);
            Verify(permanent, desired);
            return true;
        }
        catch
        {
            // After a persistence attempt the registry may have changed even if the live mode did not.
            if (persisting)
            {
                var current = permanent.Read();
                if (current != desired && current != expected)
                    throw new InvalidOperationException("Display changed externally; recovery data retained.");
                permanent.Write(expected);
                Verify(permanent, expected);
                File.Delete(Pathname);
            }
            else RestoreCore(temporary, record);
            throw;
        }
    }

    public void Replace(ISetting setting, string expected, string desired, ChangeRecord expectedRecord)
    {
        using var guard = Lock();
        var record = Read() ?? throw new InvalidOperationException("No saved change to replace");
        if (record != expectedRecord || record.Id != setting.Id || record.Previous is not null)
            throw new InvalidOperationException("The existing change is inconsistent or has changed since preview.");
        if (record.Desired != expected || setting.Read() != expected)
            throw new InvalidOperationException("The setting changed externally. Restore or resolve it first.");
        if (expected == desired) return;
        var transition = new ChangeRecord(setting.Id, record.Original, desired, expected);
        Save(transition, true);
        try
        {
            WriteExpected(setting, expected, desired);
            Verify(setting, desired);
            if (desired == record.Original) File.Delete(Pathname);
            else Save(transition with { Previous = null }, true);
        }
        catch
        {
            var current = setting.Read();
            if (current != expected && current != desired)
                throw new InvalidOperationException("Replacement failed and the setting changed externally. Recovery data retained.");
            if (current != expected) WriteExpected(setting, current, expected);
            Verify(setting, expected);
            Save(record, true);
            throw;
        }
    }

    public void Restore(ISetting setting, ChangeRecord? expected = null)
    {
        using var guard = Lock();
        var record = Read() ?? throw new InvalidOperationException("No saved change");
        if (expected is not null && expected != record)
            throw new InvalidOperationException("Recovery record changed since preview. Refresh first.");
        if (setting.Id != record.Id)
            throw new InvalidOperationException("Invalid setting for this restoration record");
        RestoreCore(setting, record);
    }

    private void RestoreCore(ISetting setting, ChangeRecord record)
    {
        var current = setting.Read();
        if (current != record.Original && current != record.Desired && current != record.Previous)
            throw new InvalidOperationException("The setting was changed externally. Restoration record retained.");
        if (current != record.Original) WriteExpected(setting, current, record.Original);
        Verify(setting, record.Original);
        File.Delete(Pathname);
    }

    private static void WriteExpected(ISetting setting, string expected, string value)
    {
        if (setting is ICompareSetting compare) compare.WriteExpected(expected, value);
        else setting.Write(value);
    }

    private static void Verify(ISetting setting, string value)
    {
        if (setting.Read() != value)
            throw new IOException("The setting did not match the requested value");
    }
}
