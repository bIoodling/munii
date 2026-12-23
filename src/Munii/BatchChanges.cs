using System;
using System.Collections.Generic;
using System.Linq;

namespace Munii;

internal sealed record PendingChange(SettingEntry Entry, string Expected, string Desired);
internal sealed record BatchOutcome(bool Success, int Applied, string Message);

internal sealed class BatchChanges(string root)
{
    public BatchOutcome Apply(IReadOnlyList<PendingChange> requested)
    {
        var changes = requested.Where(c => c.Expected != c.Desired).ToArray();
        if (changes.Select(c => c.Entry.Id).Distinct(StringComparer.Ordinal).Count() != changes.Length)
            return new(false, 0, "Duplicate setting in the batch.");
        var applied = new List<(PendingChange Change, ChangeRecord Record)>();
        try
        {
            foreach (var change in changes)
            {
                if (change.Entry.Journal(root).Pending is not null || change.Entry.Setting.Read() != change.Expected)
                    throw new InvalidOperationException($"{change.Entry.Name} changed since preview or has saved recovery data.");
            }
            foreach (var change in changes)
            {
                var journal = change.Entry.Journal(root);
                journal.Apply(change.Entry.Setting, change.Expected, change.Desired);
                applied.Add((change, new ChangeRecord(change.Entry.Id, change.Expected, change.Desired)));
            }
            return new(true, applied.Count, $"{applied.Count} changes verified.");
        }
        catch (Exception e)
        {
            var failures = new List<string>();
            foreach (var (change, record) in applied.AsEnumerable().Reverse())
            {
                try { change.Entry.Journal(root).Restore(change.Entry.Setting, record); }
                catch (Exception rollback) { failures.Add(change.Entry.Name + ": " + rollback.Message); }
            }
            return new(false, failures.Count, e.Message + (failures.Count == 0
                ? " Earlier completed changes were restored."
                : " Some earlier changes could not be restored; recovery records are retained: " + string.Join("; ", failures)));
        }
    }
}
