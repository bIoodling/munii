using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class PresetWindow : Window
{
    private readonly PowerPlan setting = new();
    private readonly ChangeJournal journal = new(System.IO.Path.Combine(SettingCatalog.Root, "power-recovery"));
    private readonly ComboBox presets = new() { Margin = new Thickness(0, 12, 0, 12) };
    private readonly TextBlock preview = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button apply = new() { Content = "Apply preset", Padding = new Thickness(16, 8, 16, 8) };
    private readonly Button restore = new() { Content = "Restore original", Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(8, 0, 0, 0) };
    private bool busy;
    private string current = "";
    private string currentName = "";
    private ChangeRecord? record;

    private string? requestedPreset;

    public PresetWindow(Window owner, string? requested = null)
    {
        requestedPreset = requested;
        Owner = owner;
        Title = "Power presets";
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Foreground = (Brush)owner.Resources["Ink"];
        Background = (Brush)owner.Resources["Surface"];
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = "Power presets", FontSize = 26, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = "Available presets use installed Windows plans. Controller, desktop and keyboard configuration remain independent.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(presets);
        panel.Children.Add(preview);
        panel.Children.Add(status);
        var buttons = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(apply);
        buttons.Children.Add(restore);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += async (_, _) => await Refresh();
        presets.SelectionChanged += (_, _) => UpdatePreview();
        apply.Click += async (_, _) => await Apply();
        restore.Click += async (_, _) => await Restore();
        Closing += (_, e) => e.Cancel = busy;
    }

    private async Task Refresh(string? message = null)
    {
        busy = true;
        apply.IsEnabled = restore.IsEnabled = presets.IsEnabled = false;
        try
        {
            var state = await Task.Run(() =>
            {
                var plans = PowerPlan.Available();
                return (Current: setting.Read(), Plans: plans,
                    Presets: PowerPresets.Build(plans, HardwareInventory.Power()), Record: journal.Pending);
            });
            current = state.Current;
            currentName = state.Plans.FirstOrDefault(p => p.Id == current)?.Name ?? current;
            record = state.Record;
            presets.ItemsSource = state.Presets;
            presets.SelectedItem = state.Presets.FirstOrDefault(p => p.Name == requestedPreset) ?? state.Presets.FirstOrDefault(p => p.Plan.Id == current) ?? state.Presets.FirstOrDefault();
            requestedPreset = null;
            status.Text = message ?? (record is null ? "No saved power plan change." : "Original plan is retained for restoration.");
        }
        catch (Exception e) { status.Text = e.Message; presets.ItemsSource = null; }
        finally { busy = false; presets.IsEnabled = true; UpdatePreview(); }
    }

    private void UpdatePreview()
    {
        var selected = presets.SelectedItem as PowerPreset;
        preview.Text = selected is null ? "No compatible standard preset is available." :
            $"{selected.Explanation}\nCurrent: {currentName}\nProposed: {selected.Plan.Name}";
        bool consistent = record is null || (record.Id == setting.Id && record.Previous is null && record.Desired == current);
        apply.IsEnabled = !busy && selected is not null && selected.Plan.Id != current && consistent;
        restore.IsEnabled = !busy && record is not null &&
            (record.Original == current || record.Desired == current || record.Previous == current);
    }

    private async Task Apply()
    {
        if (presets.SelectedItem is not PowerPreset preset) return;
        if (MessageBox.Show(this, $"Activate {preset.Plan.Name}? This changes the power plan only. The original is retained.",
            "Confirm preset", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        await Change(() =>
        {
            if (!PowerPresets.Build(PowerPlan.Available(), HardwareInventory.Power()).Any(p => p.Plan.Id == preset.Plan.Id))
                throw new InvalidOperationException("The preset is no longer compatible with the current power source.");
            if (record is null) journal.Apply(setting, current, preset.Plan.Id);
            else journal.Replace(setting, current, preset.Plan.Id, record);
        });
    }

    private async Task Restore()
    {
        if (MessageBox.Show(this, "Restore the power plan active before the first change?",
            "Confirm restoration", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Change(() => journal.Restore(setting, record));
    }

    private async Task Change(Action action)
    {
        busy = true;
        apply.IsEnabled = restore.IsEnabled = presets.IsEnabled = false;
        string message;
        try { await Task.Run(action); message = "Power plan verified"; }
        catch (Exception e) { message = e.Message; }
        await Refresh(message);
    }
}
