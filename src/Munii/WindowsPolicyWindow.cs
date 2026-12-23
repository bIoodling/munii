using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class WindowsPolicyWindow : Window
{
    private sealed record Choice(string Label, string Value) { public override string ToString() => Label; }
    private sealed record Item(PolicyState Policy, SettingEntry Entry, string? Current, ChangeRecord? Saved, string? Error);
    private readonly TextBox search = new() { MinWidth = 230, Margin = new Thickness(0, 8, 12, 8) };
    private readonly ComboBox categories = new() { MinWidth = 150, Margin = new Thickness(0, 8, 0, 8) };
    private readonly WrapPanel cards = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button apply = new() { Content = "Apply selected", Padding = new Thickness(18, 8, 18, 8) };
    private readonly Button refresh = new() { Content = "Refresh", Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(8, 0, 0, 0) };
    private readonly ScrollViewer scroll;
    private readonly Dictionary<string, string> pending = new(StringComparer.Ordinal);
    private IReadOnlyList<Item> items = Array.Empty<Item>();
    private bool busy;

    public WindowsPolicyWindow(Window owner)
    {
        Owner = owner;
        Title = "Windows policies";
        Width = 1160;
        Height = 750;
        MinWidth = 700;
        MinHeight = 490;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var layout = new DockPanel { Margin = new Thickness(24) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "Windows policies", FontSize = 27, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = "Advanced · supported user policies only. Some require signing out or restarting. Organization policy may override values.", TextWrapping = TextWrapping.Wrap });
        var filters = new WrapPanel();
        var searchGroup = new StackPanel();
        searchGroup.Children.Add(new TextBlock { Text = "Search tweaks" });
        searchGroup.Children.Add(search);
        filters.Children.Add(searchGroup);
        var categoryGroup = new StackPanel();
        categoryGroup.Children.Add(new TextBlock { Text = "Category" });
        categoryGroup.Children.Add(categories);
        filters.Children.Add(categoryGroup);
        top.Children.Add(filters);
        DockPanel.SetDock(top, Dock.Top);
        layout.Children.Add(top);
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var buttons = new WrapPanel();
        buttons.Children.Add(apply);
        buttons.Children.Add(refresh);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        scroll = new ScrollViewer { Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        layout.Children.Add(scroll);
        Content = layout;
        System.Windows.Automation.AutomationProperties.SetName(search, "Search Windows policies");
        System.Windows.Automation.AutomationProperties.SetName(categories, "Filter Windows policies by category");
        Loaded += async (_, _) => await Load();
        refresh.Click += async (_, _) => await Load();
        search.TextChanged += (_, _) => Render();
        categories.SelectionChanged += (_, _) => Render();
        scroll.SizeChanged += (_, _) => ResizeCards();
        apply.Click += async (_, _) => await Apply();
        Closing += (_, e) => e.Cancel = busy;
    }

    private void ResizeCards()
    {
        double width = Math.Max(1, scroll.ViewportWidth);
        int columns = width >= 940 ? 4 : width >= 680 ? 3 : 2;
        foreach (Border card in cards.Children) card.Width = Math.Max(200, width / columns - 12);
    }

    internal static SettingEntry Entry(PolicyDefinition definition) => new(definition.Setting,
        definition.Name, definition.Category, definition.Description, System.IO.Path.Combine("windows-policies", definition.Id),
        definition.Source, "Advanced", "Changes Windows behavior or privacy preferences; gaming performance improvement is unverified.");

    private async Task Load(string? message = null)
    {
        busy = true;
        refresh.IsEnabled = apply.IsEnabled = cards.IsEnabled = false;
        try
        {
            items = await Task.Run(() => WindowsPolicyCatalog.Discover().Select(policy =>
            {
                var entry = Entry(policy.Definition);
                try { return new Item(policy, entry, entry.Setting.Read(), entry.Journal(SettingCatalog.Root).Pending, policy.Unavailable); }
                catch (Exception e) { return new Item(policy, entry, null, null, e.Message); }
            }).ToArray());
            pending.Clear();
            categories.ItemsSource = new[] { "All" }.Concat(items.Select(i => i.Entry.Category).Distinct().Order()).ToArray();
            categories.SelectedIndex = 0;
            Render();
        }
        catch (Exception e) { message = e.Message; }
        finally
        {
            busy = false;
            refresh.IsEnabled = cards.IsEnabled = true;
            UpdateFooter();
            if (message is not null) status.Text = message;
        }
    }

    private void Render()
    {
        if (scroll is null) return;
        cards.Children.Clear();
        string query = search.Text.Trim();
        var selected = categories.SelectedItem as string;
        foreach (var item in items.Where(i => (selected is null or "All" || i.Entry.Category == selected) &&
            (query.Length == 0 || (i.Entry.Name + " " + i.Entry.Description).Contains(query, StringComparison.OrdinalIgnoreCase))))
            cards.Children.Add(Card(item));
        ResizeCards();
        UpdateFooter();
    }

    private Border Card(Item item)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = item.Entry.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = item.Entry.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) });
        stack.Children.Add(new TextBlock { Text = "Advanced", Foreground = (Brush)Owner.Resources["Muted"] });
        stack.Children.Add(new TextBlock { Text = item.Error ?? (item.Saved is not null ? "Original saved · restore in Recovery" : $"Current: {item.Policy.Describe(item.Current!)}"), TextWrapping = TextWrapping.Wrap });
        if (item.Error is null && item.Current is not null && item.Saved is null && item.Policy.Enabled is not null)
        {
            var choices = new[] {
                new Choice("Enable policy", item.Policy.Enabled),
                new Choice("Disable policy", item.Policy.Disabled!),
                new Choice("Not configured", RegistryDwordSetting.Missing)
            }.DistinctBy(c => c.Value).ToList();
            if (!choices.Any(c => c.Value == item.Current)) choices.Add(new("Keep current", item.Current));
            string value = pending.GetValueOrDefault(item.Entry.Id, item.Current);
            var control = new ComboBox { ItemsSource = choices, SelectedItem = choices.FirstOrDefault(c => c.Value == value), Margin = new Thickness(0, 10, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(control, item.Entry.Name);
            control.SelectionChanged += (_, _) =>
            {
                if (control.SelectedItem is Choice chosen)
                {
                    if (chosen.Value == item.Current) pending.Remove(item.Entry.Id);
                    else pending[item.Entry.Id] = chosen.Value;
                    UpdateFooter();
                }
            };
            stack.Children.Add(control);
        }
        return new Border
        {
            Child = stack, Padding = new Thickness(14), Margin = new Thickness(6), MinHeight = 176,
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Owner.Resources["Line"], Background = (Brush)Owner.Resources["Panel"]
        };
    }

    private void UpdateFooter()
    {
        status.Text = $"{items.Count(i => i.Error is null)} available · {pending.Count} selected changes";
        apply.IsEnabled = !busy && pending.Count > 0;
    }

    private async Task Apply()
    {
        var changes = items.Where(i => pending.ContainsKey(i.Entry.Id) && i.Current is not null)
            .Select(i => new PendingChange(i.Entry, i.Current!, pending[i.Entry.Id])).ToArray();
        if (changes.Length == 0) return;
        var confirmation = new ConfirmationWindow(this, changes,
            "User-policy values will be backed up and checked. Some changes may require a sign-out or restart. No performance gain is guaranteed.");
        if (confirmation.ShowDialog() != true) return;
        busy = true;
        cards.IsEnabled = refresh.IsEnabled = apply.IsEnabled = false;
        string message;
        try
        {
            var result = await Task.Run(() => new BatchChanges(SettingCatalog.Root).Apply(changes));
            message = result.Message;
        }
        catch (Exception e) { message = e.Message; }
        await Load(message);
    }
}
