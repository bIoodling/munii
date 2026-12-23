using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Munii;

internal sealed class ProcessWindow : Window
{
    private readonly DataGrid grid = new() { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, CanUserAddRows = false, MinHeight = 160 };
    private readonly TextBox search = new() { MinWidth = 220, Margin = new Thickness(0, 8, 10, 8) };
    private readonly Button refresh = new() { Content = "Refresh", Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel controls = new();
    private IReadOnlyList<ProcessRow> rows = Array.Empty<ProcessRow>();
    private bool busy;

    private sealed record Choice(string Name, string Value) { public override string ToString() => Name; }
    private sealed record ControlState(ProcessSetting Setting, string? Current, ulong Mask, ChangeRecord? Saved, string? Error);

    public ProcessWindow(Window owner)
    {
        Owner = owner;
        Title = "Processes";
        Width = 1140;
        Height = 760;
        MinWidth = 750;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var layout = new DockPanel { Margin = new Thickness(24) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "Processes", FontSize = 27, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = "Accessible processes sampled over half a second. Changes apply only to the selected process lifetime.", TextWrapping = TextWrapping.Wrap });
        var options = new WrapPanel();
        options.Children.Add(new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        options.Children.Add(search);
        options.Children.Add(refresh);
        top.Children.Add(options);
        top.Children.Add(status);
        DockPanel.SetDock(top, Dock.Top);
        layout.Children.Add(top);
        var split = new Grid();
        split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        split.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        AddColumn("Process", "Name", 2);
        AddColumn("PID", "Pid");
        AddColumn("CPU %", "Cpu", 1, "0.0");
        AddColumn("Working set (MB)", "RamLabel", 1.4);
        AddColumn("Private memory (MB)", "PrivateLabel", 1.4);
        grid.Background = (Brush)owner.Resources["Panel"];
        grid.Foreground = Foreground;
        grid.RowBackground = (Brush)owner.Resources["Panel"];
        grid.AlternatingRowBackground = (Brush)owner.Resources["Surface"];
        grid.GridLinesVisibility = DataGridGridLinesVisibility.None;
        split.Children.Add(grid);
        var divider = new GridSplitter { Height = 7, HorizontalAlignment = HorizontalAlignment.Stretch, Background = (Brush)owner.Resources["Line"] };
        Grid.SetRow(divider, 1);
        split.Children.Add(divider);
        var scroll = new ScrollViewer { Content = controls, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0) };
        Grid.SetRow(scroll, 2);
        split.Children.Add(scroll);
        layout.Children.Add(split);
        Content = layout;
        Loaded += async (_, _) => await Load();
        refresh.Click += async (_, _) => await Load();
        search.TextChanged += (_, _) => Filter();
        grid.SelectionChanged += async (_, _) => { if (!busy) await ShowControls(); };
        Closing += (_, e) => e.Cancel = busy;
    }

    private void AddColumn(string header, string property, double width = 1, string? format = null)
    {
        grid.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property) { StringFormat = format },
            Width = new DataGridLength(width, DataGridLengthUnitType.Star) });
    }

    private void Enable(bool enabled)
    {
        busy = !enabled;
        grid.IsEnabled = refresh.IsEnabled = search.IsEnabled = controls.IsEnabled = enabled;
    }

    private async Task Load()
    {
        Enable(false);
        status.Text = "Sampling processes…";
        try
        {
            rows = await Task.Run(ProcessInventory.Capture);
            Filter();
            status.Text = $"{rows.Count} accessible processes";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { Enable(true); }
        await ShowControls();
    }

    private void Filter()
    {
        string term = search.Text.Trim();
        grid.ItemsSource = rows.Where(r => term.Length == 0 || r.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || r.Pid.ToString().Contains(term)).ToArray();
    }

    private static ChangeJournal Journal(ProcessSetting setting) =>
        new(System.IO.Path.Combine(SettingCatalog.Root, "process-recovery", setting.Id));

    private async Task ShowControls()
    {
        controls.Children.Clear();
        if (grid.SelectedItem is not ProcessRow row)
        {
            controls.Children.Add(new TextBlock { Text = "Select a process to inspect supported controls." });
            return;
        }
        Enable(false);
        try
        {
            var values = await Task.Run(() => Enum.GetValues<ProcessControl>().Select(control =>
            {
                var setting = new ProcessSetting(row.Identity, control);
                try
                {
                    string current = setting.Read();
                    return new ControlState(setting, current, control == ProcessControl.Affinity ? setting.SystemMask() : 0,
                        Journal(setting).Pending, null);
                }
                catch (Exception e) { return new ControlState(setting, null, 0, null, e.Message); }
            }).ToArray());
            controls.Children.Add(new TextBlock { Text = $"{row.Name} · PID {row.Pid}", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var cards = new WrapPanel();
            foreach (var state in values) cards.Children.Add(Card(state));
            controls.Children.Add(cards);
        }
        finally { Enable(true); }
    }

    private Border Card(ControlState state)
    {
        string name = state.Setting.Control switch
        {
            ProcessControl.Priority => "Process priority",
            ProcessControl.Affinity => "Processor affinity",
            ProcessControl.Boost => "Dynamic priority boost",
            _ => "Memory priority"
        };
        string description = state.Setting.Control switch
        {
            ProcessControl.Priority => "Relative Windows scheduling priority. Above normal can increase contention for other processes.",
            ProcessControl.Affinity => "Limits scheduling to selected logical processors. Can reduce performance when incorrectly configured.",
            ProcessControl.Boost => "Allows temporary scheduling boosts after waiting. Disabling changes responsiveness.",
            _ => "Influences memory reclaim preference between 1 (lowest) and 5 (normal)."
        };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) });
        stack.Children.Add(new TextBlock { Text = state.Error ?? $"Current: {state.Current}", TextWrapping = TextWrapping.Wrap });
        if (state.Error is null && state.Current is not null)
        {
            Func<string?> desired;
            if (state.Setting.Control == ProcessControl.Affinity)
            {
                var checkboxes = new WrapPanel();
                var bits = new List<(CheckBox box, ulong mask)>();
                ulong current = ulong.Parse(state.Current, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                for (int index = 0; index < 64; index++)
                {
                    ulong bit = 1ul << index;
                    if ((state.Mask & bit) == 0) continue;
                    var box = new CheckBox { Content = index.ToString(), Foreground = Foreground, IsChecked = (current & bit) != 0,
                        Margin = new Thickness(0, 5, 8, 0), IsEnabled = state.Saved is null };
                    bits.Add((box, bit));
                    checkboxes.Children.Add(box);
                }
                stack.Children.Add(checkboxes);
                desired = () => bits.Aggregate(0ul, (mask, pair) => pair.box.IsChecked == true ? mask | pair.mask : mask).ToString("X", CultureInfo.InvariantCulture);
            }
            else
            {
                Choice[] choices = state.Setting.Control switch
                {
                    ProcessControl.Priority => [new("Idle", "64"), new("Below normal", "16384"), new("Normal", "32"), new("Above normal", "32768")],
                    ProcessControl.Boost => [new("Enabled", "on"), new("Disabled", "off")],
                    _ => Enumerable.Range(1, 5).Select(n => new Choice(n.ToString(), n.ToString())).ToArray()
                };
                var selection = new ComboBox { ItemsSource = choices, SelectedItem = choices.FirstOrDefault(c => c.Value == state.Current),
                    IsEnabled = state.Saved is null, Margin = new Thickness(0, 8, 0, 0) };
                stack.Children.Add(selection);
                desired = () => (selection.SelectedItem as Choice)?.Value;
            }
            var action = new Button { Content = state.Saved is null ? "Apply" : "Restore original", Margin = new Thickness(0, 10, 0, 0) };
            action.Click += async (_, _) =>
            {
                string? value = desired();
                if (state.Saved is null && (value is null || value == state.Current)) return;
                if (MessageBox.Show(this, state.Saved is null ? $"Change {name} to {value}? This affects only the selected running process." : $"Restore {name} to its original value?",
                    "Confirm process change", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                Enable(false);
                try
                {
                    await Task.Run(() =>
                    {
                        var journal = Journal(state.Setting);
                        if (state.Saved is null) journal.Apply(state.Setting, state.Current, value!);
                        else journal.Restore(state.Setting, state.Saved);
                    });
                    status.Text = "Process change verified";
                }
                catch (Exception e) { status.Text = e.Message; }
                finally { Enable(true); }
                await ShowControls();
            };
            stack.Children.Add(action);
            if (state.Saved is not null)
                stack.Children.Add(new TextBlock { Text = "Original: " + state.Saved.Original, TextWrapping = TextWrapping.Wrap });
        }
        return new Border
        {
            Width = 245, Child = stack, Margin = new Thickness(4), Padding = new Thickness(12),
            Background = (Brush)Owner.Resources["Panel"], BorderBrush = (Brush)Owner.Resources["Line"],
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12)
        };
    }
}
