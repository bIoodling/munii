using System;
using System.IO;
using System.Linq;
using Munii;

internal static class PowerTests
{
    public static void Run()
    {
        var setting = new PowerPlan();
        var before = setting.Read();
        var plans = PowerPlan.Available();
        if (!Guid.TryParse(before, out _) || !plans.Any(p => p.Id == before))
            throw new Exception("The active power plan was not enumerated");
        var other = plans.FirstOrDefault(p => p.Id != before);
        if (other is null)
        {
            Console.WriteLine("Passed power plan enumeration; alternate plan unavailable");
            return;
        }
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var journal = new ChangeJournal(directory);
        try
        {
            journal.Apply(setting, before, other.Id);
            if (setting.Read() != other.Id) throw new Exception("Activation failed");
            journal.Restore(setting);
            if (setting.Read() != before) throw new Exception("Restoration failed");
            Console.WriteLine("Passed native power plan activation and restoration");
        }
        finally
        {
            if (setting.Read() != before) setting.Write(before);
            Directory.Delete(directory, true);
        }
    }
}
