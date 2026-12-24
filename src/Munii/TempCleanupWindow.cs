using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class TempCleanupWindow : ModuleWindow
{
    public TempCleanupWindow(Window owner) : base(owner, "Temporary file quarantine",
        "Review old files in your local temporary folder. Quarantine is reversible and occupies the same disk until its contents are removed.")
    {
        Loaded += async (_, _) => await Run(Refresh);
    }
    private async Task Refresh()
    {
        Cards.Children.Clear();
        var controls = Card("Review old temporary files");
        Action(controls, "Rescan", Refresh);
        var files = await Task.Run(TempFileSetting.Discover);
        Detail(controls, $"{files.Count} candidates (up to 2,000 top-level files, unchanged for seven days).");
        var selected = new System.Collections.Generic.List<(CheckBox Check, TempFileSetting File)>();
        foreach (var file in files.Take(250))
        {
            var check = new CheckBox { Content = file.Name + $" · {file.Size / 1048576d:N1} MiB",
                Foreground = Foreground, Margin = new Thickness(0, 3, 0, 3) };
            controls.Children.Add(check);
            selected.Add((check, file));
        }
        if (files.Count > 250) Detail(controls, "Only the largest 250 scanned candidates are displayed.");
        Action(controls, "Quarantine selected", async () =>
        {
            var chosen = selected.Where(x => x.Check.IsChecked == true).Select(x => x.File).ToArray();
            if (chosen.Length == 0) return;
            if (MessageBox.Show(this, $"Move {chosen.Length} selected temporary files to reversible quarantine?",
                "Confirm quarantine", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            var errors = await Task.Run(() =>
            {
                var messages = new System.Collections.Generic.List<string>();
                foreach (var file in chosen)
                {
                    try
                    {
                        file.Prepare();
                        string original = file.Read();
                        if (!original.StartsWith("present:", StringComparison.Ordinal)) continue;
                        file.Entry().Journal(SettingCatalog.Root).Apply(file, original, "quarantined:" + original[8..]);
                    }
                    catch (Exception error) { messages.Add(file.Name + ": " + error.Message); }
                }
                return messages;
            });
            await Refresh();
            if (errors.Count > 0) Detail(Card("Files that could not be moved"), string.Join("\n", errors));
        });
        var saved = Card("Restore quarantined files");
        foreach (var entry in TempFileSetting.Saved())
        {
            Detail(saved, entry.Name);
            Action(saved, "Restore " + entry.Name, async () =>
            {
                await Task.Run(() => entry.Journal(SettingCatalog.Root).Restore(entry.Setting));
                await Refresh();
            });
        }
    }
}
