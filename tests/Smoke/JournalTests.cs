using System;
using System.IO;
using Munii;

internal static class JournalTests
{
    private sealed class Setting : ISetting
    {
        public string Id => "test";
        public string Value = "original";
        public bool FailAfterWrite;
        public string Read() => Value;
        public void Write(string value)
        {
            Value = value;
            if (FailAfterWrite)
            {
                FailAfterWrite = false;
                throw new IOException("Injected failure");
            }
        }
    }

    private static void Assert(bool condition)
    {
        if (!condition) throw new Exception("Journal assertion failed");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var journal = new ChangeJournal(directory);
            var setting = new Setting();
            Throws<InvalidOperationException>(() => journal.Apply(setting, "stale", "desired"));
            Assert(journal.Pending is null && setting.Value == "original");
            journal.Apply(setting, "original", "desired");
            journal = new ChangeJournal(directory);
            Assert(journal.Pending == new ChangeRecord("test", "original", "desired"));
            Assert(setting.Value == "desired");
            Throws<InvalidOperationException>(() => journal.Apply(setting, "desired", "other"));
            setting.Value = "external";
            Throws<InvalidOperationException>(() => journal.Restore(setting));
            Assert(journal.Pending is not null);
            setting.Value = "desired";
            journal.Restore(setting);
            Assert(setting.Value == "original" && journal.Pending is null);
            setting.FailAfterWrite = true;
            Throws<IOException>(() => journal.Apply(setting, "original", "desired"));
            Assert(setting.Value == "original" && journal.Pending is null);
            journal.Apply(setting, "original", "original");
            Assert(journal.Pending is null);
            var archived = new ChangeRecord("test", "original", "desired");
            Throws<InvalidOperationException>(() => journal.Import(setting, archived));
            Assert(journal.Pending is null && setting.Value == "original");
            setting.Value = "desired";
            journal.Import(setting, archived);
            Assert(journal.Pending == archived && setting.Value == "desired");
            Throws<InvalidOperationException>(() => journal.Import(setting, archived));
            journal.Restore(setting);
            Assert(journal.Pending is null && setting.Value == "original");
            Console.WriteLine("Passed durable journal, imported recovery and rollback checks");
        }
        finally { Directory.Delete(directory, true); }
    }
}
