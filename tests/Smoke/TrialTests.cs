using System;
using System.IO;
using System.Linq;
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

    public static void Native(string executable)
    {
        foreach (var monitor in DisplayEngine.Monitors())
        {
            if (monitor.Identity is null || DisplayEngine.Registered(monitor.Device) != monitor.Current) continue;
            var mode = DisplayEngine.Modes(monitor.Device).FirstOrDefault(m => m != monitor.Current && m.Width >= 800 && m.Height >= 600);
            if (mode is null) continue;
            try { DisplayEngine.Test(monitor.Device, mode); }
            catch (InvalidOperationException) { continue; }
            Guid token = DisplayTrial.Start(monitor, mode, executable);
            var result = DisplayTrial.Wait(token, s => s.Phase is "ready" or "failed" or "finished", TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            if (result.Phase != "ready") throw new Exception("Native display trial failed: " + result.Message);
            // Intentionally provide no confirmation: the independent process must revert.
            result = DisplayTrial.Wait(token, s => s.Phase is "failed" or "finished", TimeSpan.FromSeconds(35)).GetAwaiter().GetResult();
            if (result.Phase != "finished" || DisplayEngine.Read(monitor.Device) != monitor.Current ||
                DisplayEngine.Registered(monitor.Device) != monitor.Current)
                throw new Exception("Native display trial did not restore: " + result.Message);
            Console.WriteLine("Passed independent native display timeout and rollback");
            token = DisplayTrial.Start(monitor, mode, executable);
            result = DisplayTrial.Wait(token, s => s.Phase is "ready" or "failed" or "finished", TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            if (result.Phase != "ready") throw new Exception("Native display confirmation failed: " + result.Message);
            try
            {
                DisplayTrial.Confirm(token);
                result = DisplayTrial.Wait(token, s => s.Phase is "failed" or "finished", TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
                if (result.Phase != "finished" || DisplayEngine.Read(monitor.Device) != mode ||
                    DisplayEngine.Registered(monitor.Device) != mode)
                    throw new Exception("Confirmed native mode was not persistent: " + result.Message);
                var setting = new DisplaySetting(DisplaySetting.Identifier(monitor));
                DisplayTrial.Journal(setting.Id).Restore(setting);
                if (DisplayEngine.Read(monitor.Device) != monitor.Current ||
                    DisplayEngine.Registered(monitor.Device) != monitor.Current)
                    throw new Exception("Confirmed native mode could not restore");
                Console.WriteLine("Passed independent native display confirmation and persistent restoration");
            }
            finally
            {
                if (DisplayEngine.Read(monitor.Device) != monitor.Current ||
                    DisplayEngine.Registered(monitor.Device) != monitor.Current)
                    DisplayEngine.Set(monitor.Device, monitor.Current, true);
            }
            return;
        }
        Console.WriteLine("Skipped native mode change: no uniquely identified compatible alternate monitor mode on this runner");
    }

    public static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var monitor in BrightnessSetting.Available())
        {
            if (!BrightnessSetting.IsIdentifier(monitor.Id) || !monitor.Levels.Contains(monitor.Current))
                throw new Exception("Invalid brightness provider result");
            if (new BrightnessSetting(monitor.Id).Read() != monitor.Current.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw new Exception("Brightness provider read did not match the discovered value");
        }
        Console.WriteLine("Passed brightness provider capability query");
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
