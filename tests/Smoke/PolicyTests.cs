using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Munii;

internal static class PolicyTests
{
    [DllImport("powrprof.dll")]
    private static extern uint PowerDuplicateScheme(IntPtr root, ref Guid source, out IntPtr destination);
    [DllImport("powrprof.dll")]
    private static extern uint PowerDeleteScheme(IntPtr root, ref Guid scheme);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static void Run(bool extended = false)
    {
        var active = Guid.Parse(new PowerPlan().Read());
        uint result = PowerDuplicateScheme(IntPtr.Zero, ref active, out var pointer);
        if (result != 0) throw new Win32Exception((int)result);
        Guid plan;
        try { plan = Marshal.PtrToStructure<Guid>(pointer); }
        finally { LocalFree(pointer); }
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        int verified = 0;
        try
        {
            foreach (var definition in PowerPolicy.Definitions)
            {
                if (!extended && definition.Id.StartsWith("power-", StringComparison.Ordinal)) continue;
                foreach (bool battery in new[] { false, true })
                {
                    var policy = new PowerPolicy(plan, definition, battery);
                    string original;
                    try { original = policy.Read(); }
                    catch (Win32Exception e)
                    {
                        Console.WriteLine($"Unavailable policy {definition.Id}: {e.NativeErrorCode}");
                        continue;
                    }
                    uint value = uint.Parse(original, CultureInfo.InvariantCulture);
                    string? desired = null;
                    foreach (uint candidate in new[] { definition.Min, definition.Max })
                    {
                        if (candidate == value) continue;
                        try
                        {
                            var candidateText = candidate.ToString(CultureInfo.InvariantCulture);
                            policy.Validate(candidateText);
                            desired = candidateText;
                            break;
                        }
                        catch (InvalidOperationException) { }
                    }
                    if (desired is null)
                    {
                        Console.WriteLine($"No alternate compatible value: {policy.Id}");
                        continue;
                    }
                    var journal = new ChangeJournal(Path.Combine(root, policy.Id));
                    journal.Apply(policy, original, desired);
                    journal.Restore(policy);
                    if (policy.Read() != original) throw new Exception($"Failed restoration: {policy.Id}");
                    verified++;
                    Console.WriteLine($"Passed {definition.Name} ({(battery ? "DC" : "AC")}) apply and restore on duplicate plan");
                }
            }
            if (verified == 0 || Guid.Parse(new PowerPlan().Read()) != active)
                throw new Exception("No native policies verified or active power plan unexpectedly changed");
        }
        finally
        {
            result = PowerDeleteScheme(IntPtr.Zero, ref plan);
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (result != 0) throw new Win32Exception((int)result);
        }
    }
}
