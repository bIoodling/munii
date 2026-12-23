using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Win32;
using Munii;

internal static class RegistryPolicyTests
{
    public static void Run()
    {
        string name = "munii-ci-" + Guid.NewGuid().ToString("N");
        string key = @"Software\" + name;
        string directory = Path.Combine(Path.GetTempPath(), name);
        try
        {
            var first = new RegistryDwordSetting("fixture-a", key, "A");
            var second = new RegistryDwordSetting("fixture-b", key, "B");
            var journal = new ChangeJournal(directory);
            if (first.Read() != RegistryDwordSetting.Missing) throw new Exception("Missing registry value was not detected");
            journal.Apply(first, "missing", "dword:0");
            journal.Restore(first);
            if (first.Read() != "missing") throw new Exception("Missing value was restored as zero");
            first.Write("dword:4294967295");
            journal.Apply(first, "dword:4294967295", "dword:1");
            journal.Restore(first);
            if (first.Read() != "dword:4294967295") throw new Exception("Unsigned DWORD original was lost");
            using (var registry = Registry.CurrentUser.OpenSubKey(key, true)!)
                registry.SetValue("B", "string", RegistryValueKind.String);
            try { second.Write("dword:1"); throw new Exception("Unsupported registry type overwritten"); }
            catch (InvalidOperationException) { }
            using (var registry = Registry.CurrentUser.OpenSubKey(key, false)!)
                if ((string?)registry.GetValue("B") != "string") throw new Exception("Original string was lost");
            var definition = WindowsPolicyCatalog.Definitions[0];
            var xml = new XDocument(new XElement("policyDefinitions", new XElement("policies",
                new XElement("policy", new XAttribute("name", definition.Policy), new XAttribute("class", "User"),
                    new XAttribute("key", definition.Key), new XAttribute("valueName", definition.Value),
                    new XElement("enabledValue", new XElement("decimal", new XAttribute("value", 1))),
                    new XElement("disabledValue", new XElement("delete"))))));
            var resolved = WindowsPolicyCatalog.Resolve(definition, xml);
            if (resolved.Enabled != "dword:1" || resolved.Disabled != "missing" || resolved.Unavailable is not null)
                throw new Exception("ADMX policy resolution failed");
            xml.Descendants("policy").Single().SetAttributeValue("class", "Machine");
            if (WindowsPolicyCatalog.Resolve(definition, xml).Unavailable is null)
                throw new Exception("Machine-only policy accepted");
            if (WindowsPolicyCatalog.SupportedEdition("Core", false) ||
                WindowsPolicyCatalog.SupportedEdition("Professional", true) ||
                !WindowsPolicyCatalog.SupportedEdition("Professional", false) ||
                !WindowsPolicyCatalog.SupportedEdition("Enterprise", true))
                throw new Exception("Policy edition filtering failed");

            int verified = 0;
            var templateDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "PolicyDefinitions");
            foreach (var item in WindowsPolicyCatalog.Definitions)
            {
                string file = Path.Combine(templateDirectory, item.File);
                if (!File.Exists(file)) continue;
                var actual = WindowsPolicyCatalog.Resolve(item, XDocument.Load(file));
                if (actual.Unavailable is null) verified++;
                else Console.WriteLine($"Policy template unavailable for {item.Id}: {actual.Unavailable}");
            }
            Console.WriteLine($"Passed DWORD exact restoration and policy mapping checks ({verified} installed templates matched)");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(key, false);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
