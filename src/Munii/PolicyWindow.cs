using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class PolicyWindow : Window
{
    private readonly ComboBox plans = new() { MinWidth = 240, Margin = new Thickness(0, 8, 12, 8) };
    private readonly ComboBox source = new() { MinWidth = 130, Margin = new Thickness(0, 8, 12, 8) };
    private readonly WrapPanel cards = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ScrollViewer scroll;
    private bool busy;

    public PolicyWindow(Window owner)
    {
        Title = "Power policies";
        Owner = owner;
        Width = 1130;
        Height = 730;
        MinWidth = 650;
        MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Foreground = (Brush)owner.Resources["Ink"];
        Background = (Brush)owner.Resources["Surface"];
        var panel = new DockPanel { Margin = new Thickness(24) };
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = Title, FontSize = 26, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "Advanced · changes persist in the selected plan. Hardware and power modes may override individual policies.", TextWrapping = TextWrapping.Wrap });
        var options = new WrapPanel();
        source.Items.Add("Plugged in");
        source.Items.Add("On battery");
        source.SelectedIndex = 0;
        options.Children.Add(plans);
        options.Children.Add(source);
        heading.Children.Add(options);
        heading.Children.Add(status);
        DockPanel.SetDock(heading, Dock.Top);
        panel.Children.Add(heading);
        scroll = new ScrollViewer { Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        panel.Children.Add(scroll);
        Content = panel;
        Loaded += async (_, _) => await LoadPlans();
        plans.SelectionChanged += async (_, _) => { if (!busy) await Refresh(); };
        source.SelectionChanged += async (_, _) => { if (!busy) await Refresh(); };
        Closing += (_, e) => e.Cancel = busy;
        scroll.SizeChanged += (_, _) => ResizeCards();
    }

    private void ResizeCards()
    {
        double width = Math.Max(1, scroll.ViewportWidth);
        int columns = width >= 900 ? 4 : width >= 620 ? 3 : 2;
        foreach (Border card in cards.Children) card.Width = Math.Max(150, width / columns - 12);
    }

    private async Task LoadPlans()
    {
        busy = true;
        try
        {
            var available = await Task.Run(PowerPlan.Available);
            var active = await Task.Run(() => new PowerPlan().Read());
            plans.ItemsSource = available;
            plans.SelectedItem = available.FirstOrDefault(p => p.Id == active) ?? available.FirstOrDefault();
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { busy = false; }
        await Refresh();
    }

    private sealed record PolicyState(PowerPolicy Policy, string? Current, ChangeRecord? Saved, string? Error);

    private async Task Refresh(string? message = null)
    {
        if (plans.SelectedItem is not Plan selected) return;
        busy = true;
        plans.IsEnabled = source.IsEnabled = false;
        cards.IsEnabled = false;
        bool battery = source.SelectedIndex == 1;
        try
        {
            var settings = await Task.Run(() =>
            {
                var result = new List<PolicyState>();
                foreach (var definition in PowerPolicy.Definitions)
                {
                    var policy = new PowerPolicy(Guid.Parse(selected.Id), definition, battery);
                    try
                    {
                        var current = policy.Read();
                        var saved = Journal(policy).Pending;
                        result.Add(new(policy, current, saved, null));
                    }
                    catch (Exception e) { result.Add(new(policy, null, null, e.Message)); }
                }
                return result;
            });
            cards.Children.Clear();
            foreach (var setting in settings) cards.Children.Add(Card(setting));
            ResizeCards();
            status.Text = (message is null ? "" : message + " · ") + $"{settings.Count(s => s.Error is null)} available policies";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { busy = false; plans.IsEnabled = source.IsEnabled = cards.IsEnabled = true; }
    }

    private static ChangeJournal Journal(PowerPolicy policy) =>
        new(System.IO.Path.Combine(SettingCatalog.Root, "power-policies", policy.Id));

    private Border Card(PolicyState state)
    {
        var definition = state.Policy.Definition;
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = definition.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock { Text = definition.Category + " · " + definition.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) });
        content.Children.Add(new TextBlock { Text = state.Error ?? $"Current: {state.Current} {definition.Unit}", TextWrapping = TextWrapping.Wrap });
        var value = new TextBox { Text = state.Current ?? "", Margin = new Thickness(0, 10, 0, 5), IsEnabled = state.Error is null && state.Saved is null };
        System.Windows.Automation.AutomationProperties.SetName(value, definition.Name);
        content.Children.Add(value);
        var button = new Button { Content = state.Saved is null ? "Apply" : "Restore original", IsEnabled = state.Error is null };
        content.Children.Add(button);
        if (state.Saved is not null) content.Children.Add(new TextBlock { Text = "Saved original: " + state.Saved.Original, TextWrapping = TextWrapping.Wrap });
        button.Click += async (_, _) =>
        {
            if (busy) return;
            bool restore = state.Saved is not null;
            string requested = value.Text;
            try { if (!restore) state.Policy.Validate(requested); }
            catch (Exception e) { status.Text = e.Message; return; }
            if (MessageBox.Show(this, restore
                ? $"Restore {definition.Name} to {state.Saved!.Original}?"
                : $"Change {definition.Name} from {state.Current} to {requested}? This may affect power use, temperature or responsiveness.",
                "Confirm power policy", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            busy = true;
            cards.IsEnabled = source.IsEnabled = plans.IsEnabled = false;
            string result;
            try
            {
                await Task.Run(() =>
                {
                    var journal = Journal(state.Policy);
                    if (restore) journal.Restore(state.Policy, state.Saved);
                    else
                    {
                        state.Policy.Validate(requested);
                        journal.Apply(state.Policy, state.Current!, uint.Parse(requested, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                });
                result = "Change verified";
            }
            catch (Exception e) { result = e.Message; }
            await Refresh(result);
        };
        return new Border
        {
            Child = content, Margin = new Thickness(6), Padding = new Thickness(14), MinHeight = 230,
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Owner.Resources["Line"], Background = (Brush)Owner.Resources["Panel"]
        };
    }
}
