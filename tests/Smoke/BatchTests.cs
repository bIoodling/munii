using System;
using System.IO;
using Munii;

internal static class BatchTests
{
    private sealed class Fake(string id, bool fail = false) : ISetting
    {
        public string Id => id;
        public string Value = "old";
        public string Read() => Value;
        public void Write(string value)
        {
            if (fail) throw new IOException("Injected failure");
            Value = value;
        }
    }

    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var a = new Fake("a");
            var b = new Fake("b", true);
            var first = new PendingChange(Entry(a), "old", "new");
            var second = new PendingChange(Entry(b), "old", "new");
            var service = new BatchChanges(root);
            var outcome = service.Apply(new[] { first, second });
            if (outcome.Success || a.Value != "old" || a.Value == "new" ||
                first.Entry.Journal(root).Pending is not null)
                throw new Exception("Batch rollback failed");
            outcome = service.Apply(new[] { first, first });
            if (outcome.Success || a.Value != "old")
                throw new Exception("Duplicate change was accepted");
            outcome = service.Apply(new[] { first });
            if (!outcome.Success || a.Value != "new")
                throw new Exception("Batch apply failed");
            first.Entry.Journal(root).Restore(a);
            Console.WriteLine("Passed batch preflight and failure rollback");
        }
        finally { Directory.Delete(root, true); }
    }

    private static SettingEntry Entry(ISetting setting) => new(setting, setting.Id, "Test", "", setting.Id, "", "Safe", "");
}
