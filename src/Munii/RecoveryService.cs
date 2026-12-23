using System;
using System.Collections.Generic;
using System.Linq;

namespace Munii;

internal sealed record RecoveryItem(SettingEntry Entry, ChangeRecord? Record, string? Current, string? Error)
{
    public bool CanRestore => Record is not null && Error is null &&
        (Current == Record.Original || Current == Record.Desired || Current == Record.Previous);
    public string State => Error is not null ? Error :
        Record is null ? "No saved change" :
        Current == Record.Original ? "Original already active" :
        Record.Previous is not null && Current == Record.Previous ? "Interrupted replacement" :
        Current == Record.Desired ? "Applied" : "External change — record retained";
}

internal sealed record RecoveryOutcome(string Name, bool Success, string Message);

internal sealed class RecoveryService(string root, IReadOnlyList<SettingEntry> settings)
{
    public IReadOnlyList<RecoveryItem> Inspect() => settings.Select(Inspect).ToArray();

    private RecoveryItem Inspect(SettingEntry entry)
    {
        ChangeRecord? record = null;
        try
        {
            record = entry.Journal(root).Pending;
            if (record is not null && record.Id != entry.Id)
                return new(entry, record, null, "Recovery record identity mismatch");
            return new(entry, record, entry.Setting.Read(), null);
        }
        catch (Exception e) { return new(entry, record, null, e.Message); }
    }

    public IReadOnlyList<RecoveryOutcome> Restore(IEnumerable<RecoveryItem> selected)
    {
        var outcomes = new List<RecoveryOutcome>();
        foreach (var item in selected)
        {
            try
            {
                var entry = settings.Single(s => s.Id == item.Entry.Id);
                var journal = entry.Journal(root);
                if (item.Record is null)
                    throw new InvalidOperationException("Recovery record changed since preview. Refresh first.");
                journal.Restore(entry.Setting, item.Record);
                outcomes.Add(new(entry.Name, true, "Original restored and verified"));
            }
            catch (Exception e) { outcomes.Add(new(item.Entry.Name, false, e.Message)); }
        }
        return outcomes;
    }
}
