using System;
using System.IO;
using System.Linq;
using Munii;

internal static class PresetTests
{
    private sealed class Setting : ISetting
    {
        public string Id => "preset-test";
        public string Value = "original";
        public bool Fail;
        public string Read() => Value;
        public void Write(string value)
        {
            Value = value;
            if (Fail) { Fail = false; throw new IOException("Simulated failure"); }
        }
    }

    public static void Run()
    {
        var installed = new[] { new Plan(PowerPresets.Balanced, "Balanced"), new Plan(PowerPresets.Performance, "High performance") };
        if (PowerPresets.Build(installed, new HardwareInventory.PowerStatus { AcLine = 1 }).Count != 2 ||
            PowerPresets.Build(installed, new HardwareInventory.PowerStatus { AcLine = 0 }).Count != 1 ||
            PowerPresets.Build(Array.Empty<Plan>(), null).Count != 0)
            throw new Exception("Preset compatibility decisions failed");
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var setting = new Setting();
            var journal = new ChangeJournal(directory);
            journal.Apply(setting, "original", "first");
            journal.Replace(setting, "first", "second", journal.Pending!);
            if (journal.Pending!.Original != "original" || journal.Pending.Desired != "second")
                throw new Exception("Preset replacement lost original");
            setting.Fail = true;
            try { journal.Replace(setting, "second", "third", journal.Pending!); throw new Exception("Expected failure"); }
            catch (IOException) { }
            if (setting.Value != "second" || journal.Pending!.Desired != "second")
                throw new Exception("Failed switch did not preserve earlier preset");
            journal.Replace(setting, "second", "original", journal.Pending!);
            if (setting.Value != "original" || journal.Pending is not null)
                throw new Exception("Original preset was not restored");
            Console.WriteLine("Passed hardware-filtered presets and replacement rollback");
        }
        finally { Directory.Delete(directory, true); }
    }
}
