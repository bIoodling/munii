using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class PowerWindow : Window
{
    private readonly PowerPlan setting = new();
    private readonly ChangeJournal journal = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "munii", "power-recovery"));
    private readonly ComboBox plans = new() { MinWidth = 280, Margin = new Thickness(0, 12, 0, 12) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button apply = new() { Content = "Apply selected", Margin = new Thickness(0, 12, 8, 0) };
    private readonly Button restore = new() { Content = "Restore original", Margin = new Thickness(0, 12, 0, 0) };
    private string current = "";
    private bool busy;

    public PowerWindow(Window owner)
    {
        Owner = owner;
        Title = "Power plans";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = "Power plans", FontSize = 26, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Choose an installed Windows power plan. Higher performance settings may increase heat and battery use.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
        });
        panel.Children.Add(plans);
        panel.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(apply);
        buttons.Children.Add(restore);
        panel.Children.Add(buttons);
        Content = panel;
        apply.IsEnabled = restore.IsEnabled = false;
        Loaded += async (_, _) => await Refresh();
        apply.Click += async (_, _) => await Apply();
        restore.Click += async (_, _) => await Restore();
        Closing += (_, e) => e.Cancel = busy;
    }

    private async Task Refresh()
    {
        busy = true;
        apply.IsEnabled = restore.IsEnabled = plans.IsEnabled = false;
        try
        {
            var state = await Task.Run(() => (Plans: PowerPlan.Available(), Current: setting.Read(), Saved: journal.Pending));
            current = state.Current;
            plans.ItemsSource = state.Plans;
            plans.SelectedItem = state.Plans.FirstOrDefault(p => p.Id == current);
            status.Text = "Active plan: " + (plans.SelectedItem?.ToString() ?? current);
            if (state.Saved is not null)
                status.Text += "\nA saved change is available to restore.";
            apply.IsEnabled = state.Saved is null && state.Plans.Count > 0;
            restore.IsEnabled = state.Saved is not null;
            plans.IsEnabled = apply.IsEnabled;
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { busy = false; }
    }

    private async Task Apply()
    {
        if (plans.SelectedItem is not Plan plan || plan.Id == current) return;
        if (MessageBox.Show(this, $"Activate {plan.Name}? The previous plan will be saved for restoration.",
            "Confirm change", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Change(() => journal.Apply(setting, current, plan.Id));
    }

    private async Task Restore()
    {
        if (MessageBox.Show(this, "Restore the power plan active before munii applied its change?",
            "Confirm restoration", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Change(() => journal.Restore(setting));
    }

    private async Task Change(Action action)
    {
        busy = true;
        apply.IsEnabled = restore.IsEnabled = plans.IsEnabled = false;
        try { await Task.Run(action); }
        catch (Exception e) { MessageBox.Show(this, e.Message, "Power plan change", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { await Refresh(); }
    }
}
