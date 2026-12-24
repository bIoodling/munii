using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class NativeDesktopWindow : ModuleWindow
{
    private sealed record State(SettingEntry Entry, string? Current, ChangeRecord? Record, string? Error);
    private sealed record Selection(State State, Func<string> Desired);

    private readonly List<Selection> choices = new();
    public NativeDesktopWindow(Window owner) : base(owner, "Desktop and input preferences",
        "Documented Windows system parameters, native mouse behavior, window effects and user-controlled accessibility preferences.")
    {
        Loaded += async (_, _) => await Run(Load);
    }

    private static State Capture(SettingEntry entry)
    {
        try
        {
            string value = entry.Setting.Read();
            bool valid = entry.Setting is NativeDesktopSetting native
                ? int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && native.Valid(parsed)
                : MouseAccelerationSetting.Acceleration(value) is >= 0 and <= 2;
            var record = File.Exists(Path.Combine(SettingCatalog.Root, entry.JournalFolder, "pending.json"))
                ? entry.Journal(SettingCatalog.Root).Pending : null;
            return new(entry, value, record, valid ? null : "The current Windows value falls outside the supported editor range.");
        }
        catch (Exception e) { return new(entry, null, null, e.Message); }
    }

    private async Task Load()
    {
        Cards.Children.Clear();
        choices.Clear();
        var header = Card("Windows preferences");
        Detail(header, "Settings are read directly from Windows. Choose values, then apply selected changes. Accessibility controls are optional and are never included automatically.");
        Action(header, "Refresh native preferences", Load);
        Action(header, "Apply selected changes", ApplySelected);
        Action(header, "Open Windows Game Mode", () => { OpenSettings("ms-settings:gaming-gamemode"); return Task.CompletedTask; });
        Action(header, "Open Windows accessibility", () => { OpenSettings("ms-settings:easeofaccess"); return Task.CompletedTask; });
        Action(header, "Open Windows personalization", () => { OpenSettings("ms-settings:personalization"); return Task.CompletedTask; });
        var states = await Task.Run(() => NativeDesktopSetting.Entries()
            .Append(new MouseAccelerationSetting().Entry).Select(Capture).ToArray());
        Detail(header, $"{states.Count(state => state.Error is null)} readable and editable native preferences");
        foreach (var group in states.GroupBy(state => state.Entry.Category))
        {
            var category = Card(group.Key);
            foreach (var state in group) AddPreference(category, state);
        }
        var footer = Card("Apply preferences");
        Action(footer, "Apply selected changes", ApplySelected);
    }

    private void AddPreference(Panel category, State state)
    {
        var title = new TextBlock { Text = state.Entry.Name, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 12, 0, 3), TextWrapping = TextWrapping.Wrap };
        category.Children.Add(title);
        Detail(category, state.Entry.Description);
        if (state.Error is not null || state.Current is null)
        {
            Detail(category, state.Error ?? "Native preference unavailable.");
            return;
        }
        string current = state.Current;
        var record = state.Record;
        if (record is not null)
            Detail(category, "Original saved · restore in Recovery, or update this preference individually.");

        Func<string> desired;
        if (state.Entry.Setting is MouseAccelerationSetting)
        {
            var options = new[] { new DesktopOption(0, "Off"), new DesktopOption(1, "Level 1"), new DesktopOption(2, "Level 2") };
            var selected = new ComboBox { ItemsSource = options,
                SelectedItem = options.Single(option => option.Value == MouseAccelerationSetting.Acceleration(current)),
                Margin = new Thickness(0, 3, 0, 3) };
            category.Children.Add(selected);
            Detail(category, MouseAccelerationSetting.Describe(current));
            desired = () => MouseAccelerationSetting.WithAcceleration(current,
                ((DesktopOption)selected.SelectedItem).Value);
        }
        else if (state.Entry.Setting is NativeDesktopSetting native)
        {
            if (native.Parameter.Options is DesktopOption[] options)
            {
                var selected = new ComboBox { ItemsSource = options,
                    SelectedItem = options.Single(option => option.Value.ToString(CultureInfo.InvariantCulture) == current),
                    Margin = new Thickness(0, 3, 0, 3) };
                category.Children.Add(selected);
                desired = () => ((DesktopOption)selected.SelectedItem).Value.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                Detail(category, $"Range: {native.Minimum}–{native.Parameter.Maximum} {native.Parameter.Unit}".TrimEnd());
                var number = new TextBox { Text = current, Width = 150, HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 3, 0, 3) };
                category.Children.Add(number);
                desired = () =>
                {
                    if (!int.TryParse(number.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || !native.Valid(value))
                        throw new InvalidOperationException($"{state.Entry.Name}: select a value in the displayed range.");
                    return value.ToString(CultureInfo.InvariantCulture);
                };
            }
        }
        else return;
        var choice = new Selection(state, desired);
        choices.Add(choice);
        Action(category, "Apply this preference", async () =>
        {
            Change(state.Entry, current, choice.Desired());
            await Load();
        });
        if (record is not null)
        {
            Action(category, "Restore original", async () =>
            {
                if (MessageBox.Show(this, "Restore the saved original value for this Windows preference?",
                    "Restore preference", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                var journal = state.Entry.Journal(SettingCatalog.Root);
                journal.Restore(state.Entry.Setting, record);
                await Load();
            });
        }
    }

    private async Task ApplySelected()
    {
        var selected = choices.Select(choice => new PendingChange(choice.State.Entry, choice.State.Current!, choice.Desired()))
            .Where(change => change.Expected != change.Desired).ToArray();
        if (selected.Length == 0) return;
        if (choices.Any(choice => choice.State.Record is not null && selected.Any(change => change.Entry.Id == choice.State.Entry.Id)))
            throw new InvalidOperationException("At least one selected preference has a saved baseline. Restore it or apply that preference individually.");
        var confirmation = new ConfirmationWindow(this, selected,
            "The original native values will be saved and verified. If any write fails, previously applied changes in this batch are restored.");
        if (confirmation.ShowDialog() != true) return;
        var outcome = await Task.Run(() => new BatchChanges(SettingCatalog.Root).Apply(selected));
        if (!outcome.Success) throw new InvalidOperationException(outcome.Message);
        MessageBox.Show(this, outcome.Message, "Windows preferences", MessageBoxButton.OK, MessageBoxImage.Information);
        await Load();
    }
}
