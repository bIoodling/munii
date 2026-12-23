using System;
using System.IO;
using System.Linq;
using Munii;

internal static class RecoveryTests
{
    private sealed class FakeSetting(string id) : ISetting
    {
        public string Id => id;
        public string Value = "0";
        public string Read() => Value;
        public void Write(string value) => Value = value;
    }

    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var first = new FakeSetting("first");
            var second = new FakeSetting("second");
            var entries = new[] { Entry(first), Entry(second) };
            var service = new RecoveryService(root, entries);
            entries[0].Journal(root).Apply(first, "0", "1");
            entries[1].Journal(root).Apply(second, "0", "1");
            second.Value = "external";
            var state = service.Inspect();
            if (!state[0].CanRestore || state[1].CanRestore)
                throw new Exception("Recovery conflict detection failed");
            var outcomes = service.Restore(state);
            if (!outcomes[0].Success || outcomes[1].Success || first.Value != "0" || second.Value != "external")
                throw new Exception("Selected restoration or conflict retention failed");
            if (entries[1].Journal(root).Pending is null)
                throw new Exception("Conflicting original value was lost");
            second.Value = "1";
            var stale = service.Inspect().Single(x => x.Entry.Id == "second");
            entries[1].Journal(root).Restore(second);
            entries[1].Journal(root).Apply(second, "0", "2");
            if (service.Restore(new[] { stale })[0].Success || second.Value != "2")
                throw new Exception("Stale recovery preview was accepted");
            Console.WriteLine("Passed multi-setting restoration, conflict and stale preview checks");
        }
        finally { Directory.Delete(root, true); }
    }

    private static SettingEntry Entry(FakeSetting setting) =>
        new(setting, setting.Id, "Test", "Test setting", setting.Id, "", "Safe", "");
}
