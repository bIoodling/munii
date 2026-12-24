using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class AdapterPropertyWindow : ModuleWindow
{
    private readonly Guid adapter;
    private sealed record Choice(string Name, string Value) { public override string ToString() => Name; }

    public AdapterPropertyWindow(Window owner, Guid adapter) : base(owner, "Adapter properties",
        "Configure only values reported by this installed driver. Changes are saved without restarting the adapter; a subsequent restart may be required.")
    {
        this.adapter = adapter;
        Loaded += async (_, _) => await Run(Refresh);
    }

    private async Task Refresh()
    {
        Cards.Children.Clear();
        var overview = Card("Driver compatibility");
        Action(overview, "Refresh adapter properties", Refresh);
        var properties = await Task.Run(() => AdapterProperties.Read(adapter));
        if (properties.Count == 0) Detail(overview, "No supported numeric driver properties were reported.");
        foreach (var property in properties)
        {
            var entry = new AdapterPropertySetting(adapter, property.Key).Entry();
            var card = Card(entry.Name);
            Detail(card, "Advanced · " + entry.Description);
            var options = property.Choices.Select((value, index) => new Choice(
                index < property.Labels.Length && !string.IsNullOrWhiteSpace(property.Labels[index]) ? property.Labels[index] : value, value)).ToArray();
            var selection = new ComboBox { ItemsSource = options, SelectedItem = options.FirstOrDefault(c => c.Value == property.Value),
                Margin = new Thickness(0, 4, 0, 4) };
            card.Children.Add(selection);
            Action(card, "Apply driver property", async () =>
            {
                if (selection.SelectedItem is Choice choice)
                {
                    Change(entry, property.Value, choice.Value);
                    await Refresh();
                }
            });
            var journal = entry.Journal(SettingCatalog.Root);
            var record = journal.Pending;
            if (record is not null)
                Action(card, "Restore original", async () => { journal.Restore(entry.Setting, record); await Refresh(); });
        }
    }
}
