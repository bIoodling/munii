using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using Munii;

internal static class DnsConfigurationTests
{
    public static void Validate()
    {
        if (DnsConfiguration.Normalize("1.1.1.1, 8.8.8.8") != "1.1.1.1,8.8.8.8" ||
            DnsConfiguration.Normalize("automatic") != "automatic")
            throw new Exception("DNS normalization failed");
        foreach (string invalid in new[] { "1", "0.0.0.0", "224.0.0.1", "256.1.1.1", "::1", "1.1.1.1,1.1.1.1", "8.8.8.8 /x" })
        {
            try { DnsConfiguration.Normalize(invalid); throw new Exception("Invalid DNS state accepted"); }
            catch (ArgumentException) { }
        }
        var adapters = NetworkInventory.Read();
        int count = 0;
        foreach (var adapter in adapters)
        {
            if (adapter.Ipv4Mtu is null || !Guid.TryParse(adapter.Id, out Guid id)) continue;
            try
            {
                string state = DnsConfiguration.Read(id);
                if (DnsConfiguration.Normalize(state) != state) throw new Exception("Noncanonical DNS state");
                count++;
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (InvalidOperationException) { }
        }
        Console.WriteLine($"Passed DNS address validation and {count} native interface configuration reads");
    }

    public static void Native(string helper)
    {
        // Never modify the attached CI network. Only test an inactive adapter without a gateway.
        using (var rejected = Process.Start(new ProcessStartInfo(helper)
        {
            UseShellExecute = false, ArgumentList = { "--arbitrary-command", "cmd.exe" }
        }) ?? throw new Exception("Could not start privilege helper"))
        {
            rejected.WaitForExit();
            if (rejected.ExitCode != 87) throw new Exception("Helper accepted an unsupported operation");
        }
        foreach (var adapter in NetworkInventory.Read().Where(a => a.State == "Down" && a.Gateways.Count == 0 && a.Ipv4Mtu.HasValue))
        {
            if (!Guid.TryParse(adapter.Id, out Guid id)) continue;
            string original;
            try { original = DnsConfiguration.Read(id); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { continue; }
            var setting = new DnsSetting(id, helper);
            string desired = original == "192.0.2.1,192.0.2.2" ? "192.0.2.3" : "192.0.2.1,192.0.2.2";
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            try
            {
                var journal = new ChangeJournal(root);
                journal.Apply(setting, original, desired);
                if (setting.Read() != desired) throw new Exception("DNS helper write did not verify");
                journal.Restore(setting);
                if (setting.Read() != original) throw new Exception("DNS helper restoration did not verify");
                Console.WriteLine("Passed isolated inactive adapter DNS helper apply and exact original restoration");
                return;
            }
            finally
            {
                if (setting.Read() != original) DnsSetting.Invoke(id, setting.Read(), original, helper);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
        Console.WriteLine("Skipped native DNS write: no inactive IPv4 adapter with a readable configuration and without a gateway");
    }
}
