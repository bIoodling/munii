using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Munii;

internal static class InputTests
{
    public static void Run(bool extended = false)
    {
        string[] baseline = ["mouse-speed", "keyboard-speed", "keyboard-delay", "menu-animation", "combo-animation",
            "list-scroll", "selection-fade", "tooltip-animation", "cursor-shadow"];
        foreach (var setting in InputSetting.All.Concat(InputSetting.Desktop).Where(s => extended || baseline.Contains(s.Id)))
        {
            string original = setting.Read();
            int value = int.Parse(original, CultureInfo.InvariantCulture);
            string desired = (value == setting.Maximum ? value - 1 : value + 1).ToString(CultureInfo.InvariantCulture);
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var journal = new ChangeJournal(directory);
            try
            {
                journal.Apply(setting, original, desired);
                if (setting.Read() != desired) throw new Exception("Input change failed");
                journal.Restore(setting);
                if (setting.Read() != original) throw new Exception("Input restoration failed");
                Console.WriteLine($"Passed {setting.Name} activation and restoration");
            }
            finally
            {
                if (setting.Read() != original) setting.Write(original);
                Directory.Delete(directory, true);
            }
        }
    }
}
