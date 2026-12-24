using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class RecommendedPresetWindow : ModuleWindow
{
    private readonly ComboBox intent = new() { ItemsSource = RecommendedProfiles.Intents,
        DisplayMemberPath = nameof(RecommendedIntent.Name), Margin = new Thickness(0, 6, 0, 8) };
    private readonly ComboBox compare = new() { ItemsSource = RecommendedProfiles.Intents,
        DisplayMemberPath = nameof(RecommendedIntent.Name), Margin = new Thickness(0, 6, 0, 8) };
    private readonly TextBlock explanation = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock readiness = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button apply = new() { Content = "Apply reviewed preset", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left,
        Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 6, 0, 6) };
    private readonly Dictionary<string, CheckBox> categories = new(StringComparer.Ordinal);
    private readonly HashSet<string> lockedSettings = new(StringComparer.Ordinal);
    private readonly StackPanel details;
    private readonly StackPanel comparison;
    private RecommendedPreview? reviewed;

    public RecommendedPresetWindow(Window owner, string initialIntent = "Balanced") : base(owner, "Global presets",
        "Preview hardware-aware power and desktop preferences. Controller, keyboard and mouse configuration have independent scopes.")
    {
        foreach (string key in new[] { "Surface", "Panel", "Line", "Ink", "Muted", "Hover" })
            Resources[key] = owner.Resources[key];

        var chooser = Card("Choose global preset");
        chooser.Children.Add(intent);
        chooser.Children.Add(explanation);
        intent.SelectedItem = RecommendedProfiles.Intents.FirstOrDefault(i => i.Name == initialIntent) ??
            RecommendedProfiles.Intents.First(i => i.Name == "Balanced");
        intent.SelectionChanged += (_, _) => { UpdateExplanation(); InvalidateReview(); };
        UpdateExplanation();

        var locks = Card("Scope locks");
        Detail(locks, "Locked categories and individual settings preserve their current values when switching profiles. Settings managed by other recovery records are also preserved.");
        var row = new WrapPanel();
        foreach (var category in RecommendedProfiles.Categories)
        {
            var check = new CheckBox { Content = "Lock " + category, Foreground = Foreground,
                Margin = new Thickness(0, 5, 12, 8) };
            check.Checked += (_, _) => InvalidateReview();
            check.Unchecked += (_, _) => InvalidateReview();
            categories.Add(category, check);
            row.Children.Add(check);
        }
        locks.Children.Add(row);
        var commands = new WrapPanel();
        Action(commands, "Save locks", async () =>
        {
            var selected = Locks();
            await Task.Run(() => RecommendedProfiles.SaveLocks(selected));
            readiness.Text = "Locks saved. Preview the desired preset before applying.";
        });
        Action(commands, "Clear all locks", () =>
        {
            foreach (var check in categories.Values) check.IsChecked = false;
            lockedSettings.Clear();
            InvalidateReview();
            return Task.CompletedTask;
        });
        locks.Children.Add(commands);

        var actions = Card("Preview and apply");
        Action(actions, "Preview selected preset", Refresh);
        actions.Children.Add(readiness);
        actions.Children.Add(apply);
        Action(actions, "Open custom presets", () =>
        {
            new CustomPresetWindow(this).ShowDialog();
            InvalidateReview();
            return Task.CompletedTask;
        });
        apply.Click += async (_, _) => await Run(Apply);

        details = Card("Pending changes");
        var compareCard = Card("Compare another preset");
        Detail(compareCard, "Compare compatible recommendations using the same detected hardware and current settings.");
        compareCard.Children.Add(compare);
        compare.SelectedItem = RecommendedProfiles.Intents.First(i => i.Name == "Performance");
        Action(compareCard, "Compare recommendations", Compare);
        comparison = new StackPanel();
        compareCard.Children.Add(comparison);

        Loaded += async (_, _) => await Run(async () =>
        {
            var saved = await Task.Run(RecommendedProfiles.LoadLocks);
            foreach (var category in categories) category.Value.IsChecked = saved.Categories.Contains(category.Key);
            lockedSettings.Clear();
            foreach (var setting in saved.Settings) lockedSettings.Add(setting);
            await Refresh();
        });
    }

    private void UpdateExplanation() => explanation.Text =
        (intent.SelectedItem as RecommendedIntent)?.Explanation ?? "Select a global preset.";

    private ProfileLocks Locks() => new(categories.Where(c => c.Value.IsChecked == true).Select(c => c.Key).ToArray(),
        lockedSettings.OrderBy(v => v, StringComparer.Ordinal).ToArray());

    private void InvalidateReview()
    {
        reviewed = null;
        apply.IsEnabled = false;
        readiness.Text = "Selection or locks changed. Preview again.";
    }

    private async Task Refresh()
    {
        InvalidateReview();
        if (intent.SelectedItem is not RecommendedIntent selected) return;
        var locks = Locks();
        var preview = await Task.Run(() => RecommendedProfiles.Preview(selected.Name, locks));
        reviewed = preview;
        Render(preview);
    }

    private void Render(RecommendedPreview preview)
    {
        while (details.Children.Count > 1) details.Children.RemoveAt(details.Children.Count - 1);
        comparison.Children.Clear();
        Detail(details, preview.Environment);
        Detail(details, "Previously applied preset: " + (preview.ActiveIntent ?? "None recorded"));
        int count = preview.Rows.Count(r => r.Writes);
        int skipped = preview.Rows.Count(r => r.Action == ProfileAction.Skip);
        readiness.Text = count == 0 ? "No compatible changes are pending." :
            $"{count} compatible changes ready for review.";
        if (skipped > 0) readiness.Text += $" {skipped} locked, incompatible or externally managed settings will be preserved.";
        apply.IsEnabled = count > 0;
        foreach (var row in preview.Rows)
        {
            var panel = new DockPanel { Margin = new Thickness(0, 6, 0, 6), LastChildFill = true };
            var locked = new CheckBox { Content = "Lock", Foreground = Foreground,
                IsChecked = lockedSettings.Contains(row.LockKey), Margin = new Thickness(8, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Top };
            System.Windows.Automation.AutomationProperties.SetName(locked, "Lock " + row.Entry.Name);
            locked.Checked += (_, _) => { lockedSettings.Add(row.LockKey); InvalidateReview(); };
            locked.Unchecked += (_, _) => { lockedSettings.Remove(row.LockKey); InvalidateReview(); };
            DockPanel.SetDock(locked, Dock.Right);
            panel.Children.Add(locked);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = row.Entry.Name + " · " + row.Scope,
                TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            string action = row.Action switch
            {
                ProfileAction.Apply => "Apply",
                ProfileAction.Replace => "Replace prior preset value",
                ProfileAction.Restore => "Restore original",
                ProfileAction.Keep => "No change",
                _ => "Preserve current value"
            };
            Detail(text, $"{Display(row, row.Current, preview.Plans)} → {Display(row, row.Target, preview.Plans)} · {action}");
            Detail(text, row.Explanation);
            panel.Children.Add(text);
            details.Children.Add(panel);
        }
        if (preview.Rows.Count == 0) Detail(details, "No global preset settings are owned by this profile scope.");
    }

    private static string Display(RecommendationRow row, string? value, IReadOnlyList<Plan> plans)
    {
        if (value is null) return "Unavailable";
        if (row.Entry.Setting is PowerPlan)
            return plans.FirstOrDefault(p => p.Id == value)?.Name ?? "Plan unavailable";
        if (row.Entry.Setting is PowerPolicy policy)
        {
            if (policy.Definition.Id == "cpu-boost")
                return value switch { "0" => "Disabled", "1" => "Enabled", "2" => "Aggressive", _ => value };
            return value + " " + policy.Definition.Unit;
        }
        return row.Entry.Display(value);
    }

    private async Task Apply()
    {
        var preview = reviewed ?? throw new InvalidOperationException("Preview this preset before applying.");
        var changes = preview.Rows.Count(r => r.Writes);
        if (changes == 0) return;
        if (MessageBox.Show(this, $"Apply {changes} compatible changes? Processor policies can affect temperature, energy use and workload performance. Original values and recovery ownership are retained.",
            "Confirm global preset", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        InvalidateReview();
        var outcome = await Task.Run(() => RecommendedProfiles.Apply(preview));
        await Refresh();
        readiness.Text = outcome.Message + "\n" + readiness.Text;
    }

    private async Task Compare()
    {
        if (intent.SelectedItem is not RecommendedIntent left || compare.SelectedItem is not RecommendedIntent right)
            throw new InvalidOperationException("Select both intents.");
        var locks = Locks();
        var pair = await Task.Run(() => (Left: RecommendedProfiles.Preview(left.Name, locks),
            Right: RecommendedProfiles.Preview(right.Name, locks)));
        comparison.Children.Clear();
        Detail(comparison, left.Name + " / " + right.Name);
        var a = pair.Left.Rows.ToDictionary(r => r.Entry.Id, StringComparer.Ordinal);
        var b = pair.Right.Rows.ToDictionary(r => r.Entry.Id, StringComparer.Ordinal);
        int differences = 0;
        foreach (string id in a.Keys.Concat(b.Keys).Distinct(StringComparer.Ordinal))
        {
            var first = a.GetValueOrDefault(id);
            var second = b.GetValueOrDefault(id);
            if (first?.Target == second?.Target && first?.Action == second?.Action) continue;
            differences++;
            var row = first ?? second!;
            string one = first is null ? "Outside intent" : Display(first, first.Target, pair.Left.Plans) + " · " + first.Action;
            string two = second is null ? "Outside intent" : Display(second, second.Target, pair.Right.Plans) + " · " + second.Action;
            Detail(comparison, row.Entry.Name + " · " + row.Scope + "\n" + one + " / " + two);
        }
        if (differences == 0) Detail(comparison, "No different compatible recommendations on this hardware.");
    }
}
