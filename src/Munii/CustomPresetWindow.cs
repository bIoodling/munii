using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class CustomPresetWindow : ModuleWindow
{
    private sealed record LibraryChoice(StoredCustomPreset Preset)
    {
        public string Label => Preset.Document.Name;
    }

    private sealed record Choice(string Label, string Value);
    private sealed record Editor(PresetSettingState State, CheckBox Include, Func<string?> Desired);
    private readonly ComboBox library = new() { DisplayMemberPath = nameof(LibraryChoice.Label), MinWidth = 250,
        Margin = new Thickness(0, 6, 0, 8) };
    private readonly TextBox name = new() { MaxLength = 80, Margin = new Thickness(0, 6, 0, 8) };
    private readonly List<Editor> editors = new();
    private StoredCustomPreset? editing;
    private StackPanel? previewPanel;

    public CustomPresetWindow(Window owner) : base(owner, "Custom presets",
        "Capture, edit and share reversible Windows power, keyboard, mouse and desktop settings.")
    {
        var files = Card("Preset library");
        Detail(files, "Saved presets");
        files.Children.Add(library);
        var actions = new WrapPanel();
        Action(actions, "Load selected", async () =>
        {
            if (library.SelectedItem is not LibraryChoice choice) throw new InvalidOperationException("Select a saved preset.");
            editing = choice.Preset;
            await BuildEditor(editing.Document);
        });
        Action(actions, "Capture current settings", async () =>
        {
            editing = null;
            await BuildEditor(null);
            library.SelectedIndex = -1;
        });
        Action(actions, "Import JSON", Import);
        files.Children.Add(actions);
        Detail(files, "Preset name");
        files.Children.Add(name);

        var commands = new WrapPanel();
        Action(commands, "Save preset", async () => await Save(false));
        Action(commands, "Save as new", async () => await Save(true));
        Action(commands, "Export JSON", Export);
        files.Children.Add(commands);
        Detail(files, "Imports accept only known setting identifiers and values. Loading a preset does not change Windows.");

        Loaded += async (_, _) => await Run(async () =>
        {
            await LoadLibrary(null);
            await BuildEditor(null);
        });
    }

    private async Task LoadLibrary(Guid? selected)
    {
        var files = await Task.Run(CustomPresets.List);
        var choices = files.Select(f => new LibraryChoice(f)).ToArray();
        library.ItemsSource = choices;
        library.SelectedItem = choices.FirstOrDefault(c => c.Preset.Id == selected);
    }

    private async Task Save(bool forceNew)
    {
        var document = Document();
        var original = forceNew ? null : editing;
        var saved = await Task.Run(() => CustomPresets.Save(document, original));
        editing = saved;
        await LoadLibrary(saved.Id);
    }

    private async Task Import()
    {
        var picker = new OpenFileDialog { Filter = "munii preset JSON (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog(this) != true) return;
        var document = await Task.Run(() => CustomPresets.Read(picker.FileName));
        editing = null;
        library.SelectedIndex = -1;
        await BuildEditor(document);
    }

    private async Task Export()
    {
        var document = Document();
        var picker = new SaveFileDialog { Filter = "munii preset JSON (*.json)|*.json", DefaultExt = ".json",
            AddExtension = true, FileName = "munii-preset.json", OverwritePrompt = true };
        if (picker.ShowDialog(this) == true)
            await Task.Run(() => CustomPresets.Export(picker.FileName, document));
    }

    private async Task BuildEditor(CustomPresetDocument? document)
    {
        while (Cards.Children.Count > 1) Cards.Children.RemoveAt(Cards.Children.Count - 1);
        editors.Clear();
        previewPanel = null;
        name.Text = document?.Name ?? "My preset";
        var data = await Task.Run(() => (States: CustomPresets.Inspect(), Plans: CustomPresets.AvailablePlans()));
        var initial = document?.Values.ToDictionary(v => v.Id, v => v.Value, StringComparer.Ordinal);
        var controls = Card("Settings to include");
        Detail(controls, "Choose settings and desired values. Power plans are system-wide. Changes with existing restoration records must be restored before a different value can be applied.");
        var options = new WrapPanel();
        var selectAll = new Button { Content = "Select available", Margin = new Thickness(0, 6, 8, 6),
            Padding = new Thickness(12, 6, 12, 6) };
        selectAll.Click += (_, _) =>
        {
            foreach (var editor in editors)
                if (editor.State.Error is null && editor.Desired() is not null)
                    editor.Include.IsChecked = true;
        };
        options.Children.Add(selectAll);
        var clear = new Button { Content = "Select none", Margin = new Thickness(0, 6, 8, 6),
            Padding = new Thickness(12, 6, 12, 6) };
        clear.Click += (_, _) =>
        {
            foreach (var editor in editors) editor.Include.IsChecked = false;
        };
        options.Children.Add(clear);
        Action(options, "Preview changes", Preview);
        controls.Children.Add(options);

        foreach (var category in data.States.GroupBy(s => s.Entry.Category))
        {
            var section = Card(category.Key);
            foreach (var state in category)
            {
                string? stored = null;
                bool included = initial is null ? state.Error is null && state.Current is not null :
                    initial.TryGetValue(state.Entry.Id, out stored);
                string? target = stored ?? state.Current;
                section.Children.Add(CreateEditor(state, target, included, data.Plans));
            }
        }
        var commands = Card("Apply or restore");
        Action(commands, "Preview changes", Preview);
        Action(commands, "Restore originals for included settings", Restore);
        previewPanel = Card("Preview");
        Detail(previewPanel, "Preview selected changes before applying them.");
    }

    private FrameworkElement CreateEditor(PresetSettingState state, string? target, bool include, IReadOnlyList<Plan> plans)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5), LastChildFill = true };
        var check = new CheckBox { Content = state.Entry.Name, Foreground = Foreground, IsChecked = include,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        System.Windows.Automation.AutomationProperties.SetName(check, "Include " + state.Entry.Name);
        Func<string?> desired;
        FrameworkElement control;
        if (state.Entry.Setting is PowerPlan)
        {
            var choices = plans.Select(p => new Choice(p.Name, p.Id)).ToList();
            if (target is not null && !choices.Any(c => c.Value == target))
                choices.Add(new Choice("Unavailable plan", target));
            var combo = new ComboBox { ItemsSource = choices, DisplayMemberPath = nameof(Choice.Label),
                SelectedItem = choices.FirstOrDefault(c => c.Value == target), MinWidth = 165, MaxWidth = 255 };
            combo.SelectionChanged += (_, _) => Invalidate();
            desired = () => (combo.SelectedItem as Choice)?.Value;
            control = combo;
        }
        else if (state.Entry.Setting is InputSetting input && input.Minimum == 0 && input.Maximum == 1)
        {
            var choices = new[] { new Choice("Off", "0"), new Choice("On", "1") };
            var combo = new ComboBox { ItemsSource = choices, DisplayMemberPath = nameof(Choice.Label),
                SelectedItem = choices.FirstOrDefault(c => c.Value == target), MinWidth = 110 };
            combo.SelectionChanged += (_, _) => Invalidate();
            desired = () => (combo.SelectedItem as Choice)?.Value;
            control = combo;
        }
        else
        {
            var inputSetting = (InputSetting)state.Entry.Setting;
            var box = new TextBox { Text = target ?? "", MinWidth = 90, MaxLength = 12,
                ToolTip = $"Allowed: {inputSetting.Minimum} to {inputSetting.Maximum}" };
            box.TextChanged += (_, _) => Invalidate();
            desired = () => box.Text.Trim();
            control = box;
        }
        System.Windows.Automation.AutomationProperties.SetName(control, state.Entry.Name + " desired value");
        DockPanel.SetDock(control, Dock.Right);
        control.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(control);
        var label = new StackPanel();
        label.Children.Add(check);
        var suffix = state.Saved is null ? "" : " · Restoration record saved";
        Detail(label, state.Error ?? "Current: " + Display(state.Entry, state.Current!, plans) + suffix);
        row.Children.Add(label);
        check.Checked += (_, _) => Invalidate();
        check.Unchecked += (_, _) => Invalidate();
        editors.Add(new(state, check, desired));
        return row;
    }

    private static string Display(SettingEntry setting, string value, IReadOnlyList<Plan> plans) =>
        setting.Setting is PowerPlan ? plans.FirstOrDefault(p => p.Id == value)?.Name ?? "Unavailable plan" :
        setting.Display(value);

    private CustomPresetDocument Document()
    {
        var values = editors.Where(e => e.Include.IsChecked == true).Select(e =>
        {
            string? target = e.Desired();
            if (string.IsNullOrWhiteSpace(target)) throw new InvalidOperationException("Select a value for " + e.State.Entry.Name);
            return new CustomPresetValue(e.State.Entry.Id, target);
        });
        return CustomPresets.Create(name.Text, values);
    }

    private void Invalidate()
    {
        if (previewPanel is null) return;
        ClearPreview();
        Detail(previewPanel, "Settings edited. Preview changes again before applying.");
    }

    private void ClearPreview()
    {
        if (previewPanel is null) return;
        while (previewPanel.Children.Count > 1) previewPanel.Children.RemoveAt(previewPanel.Children.Count - 1);
    }

    private async Task Preview()
    {
        var document = Document();
        var preview = await Task.Run(() => CustomPresets.Preview(document));
        var panel = previewPanel ?? throw new InvalidOperationException("Preview panel unavailable.");
        ClearPreview();
        int changes = preview.Lines.Count(p => p.State.Current != p.Desired);
        Detail(panel, $"{changes} proposed changes across {preview.Lines.Count} included settings.");
        foreach (var line in preview.Lines)
        {
            var entry = line.State.Entry;
            string current = line.State.Current is null ? "Unavailable" : Display(entry, line.State.Current, preview.Plans);
            string desired = Display(entry, line.Desired, preview.Plans);
            string summary = $"{entry.Name}: {current} → {desired}";
            if (line.Problem is not null) summary += "\n" + line.Problem;
            else if (entry.Setting is PowerPlan && line.State.Current != line.Desired)
                summary += "\nMay change system-wide energy consumption and temperature.";
            Detail(panel, summary);
        }
        if (!preview.CanApply)
        {
            Detail(panel, changes == 0 ? "Included settings already match their desired values." : "Resolve reported conflicts before applying.");
            return;
        }
        Action(panel, "Apply previewed changes", async () =>
        {
            var latest = Document();
            if (MessageBox.Show(this, $"Apply {changes} previewed changes? Original values are retained for restoration. A partial failure triggers rollback.",
                "Confirm custom preset", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            var outcome = await Task.Run(() => CustomPresets.Apply(latest, preview));
            await BuildEditor(latest);
            ClearPreview();
            Detail(previewPanel!, outcome.Message);
        });
    }

    private async Task Restore()
    {
        var document = Document();
        if (MessageBox.Show(this, "Restore recorded original values for included settings? This also includes recovery records created in other panels.",
            "Restore included settings", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        var results = await Task.Run(() => CustomPresets.Restore(document));
        await BuildEditor(document);
        ClearPreview();
        var panel = previewPanel!;
        if (results.Count == 0) Detail(panel, "No included settings have a saved restoration record.");
        foreach (var result in results)
            Detail(panel, $"{result.Name}: {result.Message}");
    }
}
