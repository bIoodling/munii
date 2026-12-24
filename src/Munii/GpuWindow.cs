using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class GpuWindow : ModuleWindow
{
    public GpuWindow(Window owner) : base(owner, "GPU", "Graphics hardware, video memory, performance priorities and driver profiles.")
    {
        Loaded += async (_, _) => await Run(Load);
    }

    private async Task Load()
    {
        Cards.Children.Clear();
        var controls = Card("Graphics preferences");
        Action(controls, "Refresh graphics hardware", Load);
        Detail(controls, "Windows graphics settings manages hardware-accelerated GPU scheduling, per-application GPU preferences, Auto HDR and supported windowed-game optimizations. Availability is determined by Windows and the active driver.");
        Action(controls, "Open Windows graphics settings", () => { OpenSettings("ms-settings:display-advancedgraphics"); return Task.CompletedTask; });
        Action(controls, "Open Windows display settings", () => { OpenSettings("ms-settings:display"); return Task.CompletedTask; });
        var adapters = await Task.Run(GraphicsInventory.Read);
        foreach (var adapter in adapters)
            Detail(Card(adapter.Name), adapter.Describe());
        var usage = Card("Graphics usage");
        try
        {
            var sample = await Task.Run(SystemBenchmark.Capture);
            Detail(usage,
                $"Busiest reported engine: {(sample.GpuBusiestEnginePercent is double load ? load.ToString("0") + "%" : "Unavailable")}\n" +
                $"Dedicated video memory in use: {(sample.DedicatedGpuBytes is double memory ? (memory / 1073741824d).ToString("N2") + " GB" : "Unavailable")}");
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Detail(usage, "Graphics performance counters unavailable.");
        }
        if (adapters.Any(adapter => adapter.VendorId == 0x1002 && !adapter.Software))
            VendorProgram(controls, "AMD Software", "AMD", "CNext", "CNext", "RadeonSoftware.exe");
        if (adapters.Any(adapter => adapter.VendorId == 0x10de && !adapter.Software))
            VendorProgram(controls, "NVIDIA Control Panel", "NVIDIA Corporation", "Control Panel Client", "nvcplui.exe");

        if (adapters.All(adapter => adapter.VendorId != 0x10de || adapter.Software))
        {
            Detail(controls, "The native NVIDIA profile controls require an NVIDIA adapter. AMD and Intel graphics preferences are currently managed through Windows and their installed vendor utilities.");
            return;
        }

        var driverCard = Card("NVIDIA driver profile");
        Detail(driverCard, "These controls operate on the NVIDIA base profile. Game-specific driver profiles can override the base profile. Changes may require restarting the game. The preceding value is retained for recovery.");
        IReadOnlyList<(NvidiaSetting Setting, string Value)> available;
        try { available = await Task.Run(NvidiaSetting.Available); }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Detail(driverCard, e.Message);
            return;
        }
        if (available.Count == 0)
        {
            Detail(driverCard, "The installed driver does not expose compatible controls from this catalogue.");
            return;
        }
        Detail(driverCard, "Options are restricted to known NVIDIA driver values. Presets apply only controls exposed by this driver and require a fresh recovery baseline.");
        Action(driverCard, "Preview performance profile", () => Preset(available, performance: true));
        Action(driverCard, "Preview quality profile", () => Preset(available, performance: false));

        foreach (var item in available)
        {
            var setting = item.Setting;
            var card = Card(setting.Definition.Name);
            Detail(card, setting.Definition.Description);
            var options = new[] { new NvidiaOption(NvidiaSetting.Default, NvidiaSetting.Default) }
                .Concat(setting.Definition.Options).ToArray();
            var combo = new ComboBox { ItemsSource = options, SelectedItem = options.Single(option => option.Value == item.Value),
                Margin = new Thickness(0, 6, 0, 4) };
            card.Children.Add(combo);
            Action(card, "Apply", async () =>
            {
                if (combo.SelectedItem is not NvidiaOption selected) return;
                Change(setting.Entry, item.Value, selected.Value);
                await Load();
            });
        }
    }

    private async Task Preset(IReadOnlyList<(NvidiaSetting Setting, string Value)> available, bool performance)
    {
        var desired = performance ? new Dictionary<string, string>
        {
            ["power"] = "1", ["texture-quality"] = "10", ["shader-cache"] = "1", ["fxaa"] = "0"
        } : new Dictionary<string, string>
        {
            ["power"] = "5", ["texture-quality"] = "4294967286", ["shader-cache"] = "1", ["anisotropic-optimization"] = "0",
            ["trilinear-optimization"] = "0"
        };
        var changes = available.Where(item => desired.ContainsKey(item.Setting.Definition.Id) &&
                item.Value != desired[item.Setting.Definition.Id] &&
                item.Setting.Definition.Options.Any(option => option.Value == desired[item.Setting.Definition.Id]))
            .Select(item => new PendingChange(item.Setting.Entry, item.Value, desired[item.Setting.Definition.Id])).ToArray();
        if (changes.Length == 0) throw new InvalidOperationException("All compatible preset values are already active.");
        var preview = string.Join("\n", changes.Select(change =>
        {
            var setting = (NvidiaSetting)change.Entry.Setting;
            return $"{change.Entry.Name}: {setting.Definition.Options.Single(option => option.Value == change.Desired).Label}";
        }));
        string name = performance ? "Performance" : "Quality";
        if (MessageBox.Show(this, name + " driver profile\n\n" + preview +
            "\n\nA batch with preexisting saved changes must first be restored in Recovery.",
            "Confirm GPU profile", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        var outcome = await Task.Run(() => new BatchChanges(SettingCatalog.Root).Apply(changes));
        if (!outcome.Success) throw new InvalidOperationException(outcome.Message);
        MessageBox.Show(this, outcome.Message, "GPU profile", MessageBoxButton.OK, MessageBoxImage.Information);
        await Load();
    }

    private void VendorProgram(Panel card, string label, params string[] relative)
    {
        var path = System.IO.Path.Combine(new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) }.Concat(relative).ToArray());
        if (!System.IO.File.Exists(path)) return;
        Action(card, "Open " + label, () =>
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            return Task.CompletedTask;
        });
    }
}
