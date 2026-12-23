using System;
using System.IO;
using Munii;

internal static class TrialTests
{
    private sealed class Values { public string Live = "original", Saved = "original"; }
    private sealed class Setting(Values values, bool persistent) : ISetting
    {
        public string Id => "trial";
        public string Read() => values.Live;
        public void Write(string value)
        {
            values.Live = value;
            if (persistent) values.Saved = value;
        }
    }

    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var state = new Values();
            var temporary = new Setting(state, false);
            var permanent = new Setting(state, true);
            var journal = new ChangeJournal(directory);
            if (journal.Trial(temporary, permanent, "original", "trial", () => false) ||
                state.Live != "original" || state.Saved != "original" || journal.Pending is not null)
                throw new Exception("Unconfirmed trial did not revert");
            if (!journal.Trial(temporary, permanent, "original", "trial", () => true) ||
                state.Live != "trial" || state.Saved != "trial" || journal.Pending?.Original != "original")
                throw new Exception("Confirmed trial was not durably saved");
            journal.Restore(permanent);
            if (state.Live != "original" || state.Saved != "original" || journal.Pending is not null)
                throw new Exception("Confirmed trial could not restore");
            var mode = new DisplayMode(1920, 1080, 144, 32, 0);
            if (DisplaySetting.Decode(DisplaySetting.Encode(mode)) != mode)
                throw new Exception("Display mode serialization failed");
            Console.WriteLine("Passed timed display trial transaction and restoration simulation");
        }
        finally { Directory.Delete(directory, true); }
    }
}
