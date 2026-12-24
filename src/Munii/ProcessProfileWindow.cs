using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class ProcessProfileWindow : ModuleWindow
{
    public ProcessProfileWindow(Window owner) : base(owner, "Process profiles",
        "Save scheduling preferences for a verified executable. Apply them manually to matching running instances.")
    {
        Loaded += async (_, _) => await Run(Refresh);
    }

    private async Task Refresh()
    {
        Cards.Children.Clear();
        var editor = Card("Create profile");
        var candidates = await Task.Run(() => ProcessProfileEngine.Candidates());
        var targets = new ComboBox { ItemsSource = candidates, DisplayMemberPath = "Identity.Name" };
        editor.Children.Add(targets);
        var priority = new ComboBox { ItemsSource = Enum.GetValues<ProfileProcessPriority>(), SelectedItem = ProfileProcessPriority.Normal };
        Detail(editor, "Process priority");
        editor.Children.Add(priority);
        var boost = new CheckBox { Content = "Dynamic boost (mixed preserves current)", IsThreeState = true, IsChecked = null, Foreground = Foreground };
        editor.Children.Add(boost);
        Action(editor, "Save profile", async () =>
        {
            if (targets.SelectedItem is not ExecutableCandidate candidate) throw new InvalidOperationException("Choose a running process.");
            var target = await Task.Run(() => ProcessProfileEngine.Capture(candidate));
            var profile = new ExecutableProfile(Guid.NewGuid(), candidate.Identity.Name, target.Target,
                (ProfileProcessPriority)priority.SelectedItem, boost.IsChecked, null, null, null);
            ProcessProfileStore.Save(profile);
            await Refresh();
        });
        Action(editor, "Refresh", Refresh);
        foreach (var profile in ProcessProfileStore.All())
        {
            var panel = Card(profile.Name);
            Detail(panel, $"Priority {profile.Priority} · Dynamic boost {profile.DynamicBoost?.ToString() ?? "unchanged"}");
            Action(panel, "Preview and apply", async () =>
            {
                var preview = await Task.Run(() => ProcessProfileEngine.Preview(profile));
                var changes = preview.Processes.SelectMany(p => p.Changes.Select(c =>
                    $"PID {p.Identity.Pid} · {c.Entry.Name} {c.Expected} → {c.Desired}")).ToArray();
                if (changes.Length == 0) { Detail(panel, "No eligible changes for running instances."); return; }
                if (MessageBox.Show(this, string.Join("\n", changes), "Apply process profile", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                var results = await Task.Run(() => ProcessProfileEngine.Apply(preview));
                Detail(panel, string.Join("\n", results));
            });
            Action(panel, "Delete profile", async () =>
            {
                if (MessageBox.Show(this, "Delete saved profile?", profile.Name, MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                ProcessProfileStore.Delete(profile.Id);
                await Refresh();
            });
        }
    }
}
