using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class RecoveryWindow : Window
{
    private RecoveryService service = new(SettingCatalog.Root, SettingCatalog.All);
    private readonly StackPanel cards = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button restore = new() { Content = "Restore selected", Padding = new Thickness(18, 8, 18, 8) };
    private readonly Button select = new() { Content = "Select all restorable", Padding = new Thickness(18, 8, 18, 8) };
    private readonly Button refresh = new() { Content = "Refresh", Padding = new Thickness(18, 8, 18, 8) };
    private readonly Button attach = new() { Content = "Import recovery records", Padding = new Thickness(18, 8, 18, 8) };
    private readonly Button backup = new() { Content = "Export backup records", Padding = new Thickness(18, 8, 18, 8) };
    private readonly Button point = new() { Content = "Create Windows restore point", Padding = new Thickness(18, 8, 18, 8) };
    private readonly List<(CheckBox Control, RecoveryItem Item)> choices = new();
    private bool busy;

    public RecoveryWindow(Window owner)
    {
        Title = "Recovery";
        Owner = owner;
        Width = 740;
        Height = 620;
        MinWidth = 570;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        ShowInTaskbar = false;
        var panel = new DockPanel { Margin = new Thickness(26) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        header.Children.Add(new TextBlock { Text = "Recovery", FontSize = 26, FontWeight = FontWeights.SemiBold });
        header.Children.Add(status);
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        var footer = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var button in new[] { select, restore, refresh, backup, attach, point })
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            footer.Children.Add(button);
        }
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        panel.Children.Add(new ScrollViewer { Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        Loaded += async (_, _) => await Refresh();
        refresh.Click += async (_, _) => await Refresh();
        select.Click += (_, _) =>
        {
            foreach (var (control, _) in choices) if (control.IsEnabled) control.IsChecked = true;
        };
        restore.Click += async (_, _) => await RestoreSelected();
        backup.Click += (_, _) => ExportBackup();
        attach.Click += async (_, _) => await ImportBackup();
        point.Click += async (_, _) =>
        {
            if (busy || MessageBox.Show(this, "Create a Windows restore point using administrator permission?",
                "System Protection", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            SetBusy(true);
            try { await Task.Run(RestorePoint.Create); status.Text = "New Windows restore point verified."; }
            catch (Exception error) { status.Text = error.Message; }
            finally { SetBusy(false); }
        };
        Closing += (_, e) => e.Cancel = busy;
        restore.IsEnabled = false;
    }

    private void SetBusy(bool value)
    {
        busy = value;
        select.IsEnabled = refresh.IsEnabled = backup.IsEnabled = attach.IsEnabled = point.IsEnabled = !value;
        restore.IsEnabled = !value && choices.Any(c => c.Control.IsChecked == true);
    }

    private async Task Refresh(string? outcome = null)
    {
        SetBusy(true);
        status.Text = "Checking saved values and live settings…";
        try
        {
            service = new RecoveryService(SettingCatalog.Root, SettingCatalog.All);
            var items = await Task.Run(service.Inspect);
            cards.Children.Clear();
            choices.Clear();
            foreach (var item in items.Where(i => i.Record is not null || i.Error is not null))
            {
                var check = new CheckBox
                {
                    Content = item.Entry.Name, Foreground = Foreground,
                    IsEnabled = item.CanRestore, FontSize = 17, FontWeight = FontWeights.SemiBold
                };
                check.Checked += (_, _) => restore.IsEnabled = !busy;
                check.Unchecked += (_, _) => restore.IsEnabled = !busy && choices.Any(c => c.Control.IsChecked == true);
                choices.Add((check, item));
                var stack = new StackPanel();
                stack.Children.Add(check);
                stack.Children.Add(new TextBlock { Text = item.Entry.Category + " · " + item.State, TextWrapping = TextWrapping.Wrap });
                if (item.Record is not null)
                    stack.Children.Add(new TextBlock
                    {
                        Text = $"Original: {item.Entry.Display(item.Record.Original)}\nApplied: {item.Entry.Display(item.Record.Desired)}\nCurrent: {(item.Current is null ? "Unavailable" : item.Entry.Display(item.Current))}",
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
                    });
                cards.Children.Add(new Border
                {
                    Child = stack, Padding = new Thickness(16), CornerRadius = new CornerRadius(12),
                    Margin = new Thickness(0, 0, 0, 8), Background = (Brush)Owner.Resources["Panel"],
                    BorderBrush = (Brush)Owner.Resources["Line"], BorderThickness = new Thickness(1)
                });
            }
            int pending = items.Count(i => i.Record is not null);
            status.Text = (outcome is null ? "" : outcome + "\n") +
                $"{pending} saved changes · {items.Count(i => i.CanRestore)} restorable";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { SetBusy(false); }
    }

    private async Task ImportBackup()
    {
        if (busy) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "JSON backup (*.json)|*.json", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        SetBusy(true);
        try
        {
            var preview = await Task.Run(() => RecoveryArchive.Preview(dialog.FileName));
            var eligible = preview.Where(item => item.Entry is not null && item.Error is null).ToArray();
            string message = $"{eligible.Length} compatible records · {preview.Count - eligible.Length} skipped. ";
            if (eligible.Length == 0) { status.Text = message + string.Join("\n", preview.Take(6).Select(i => i.Error)); return; }
            string labels = string.Join("\n", eligible.Take(12).Select(i => $"{i.Entry!.Name}: {i.Entry.Display(i.Record.Desired)} → {i.Entry.Display(i.Record.Original)}"));
            if (MessageBox.Show(this, message + "\nOnly recovery records matching live values are attached; Windows settings are unchanged until you choose to restore.\n\n" + labels,
                "Import recovery records", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            int completed = 0;
            var errors = new List<string>();
            await Task.Run(() =>
            {
                foreach (var item in eligible)
                {
                    var entry = item.Entry!;
                    try { entry.Journal(SettingCatalog.Root).Import(entry.Setting, item.Record); completed++; }
                    catch (Exception error) { errors.Add(entry.Name + ": " + error.Message); }
                }
            });
            await Refresh($"{completed} records attached; {errors.Count} failed. " + string.Join("\n", errors));
        }
        catch (Exception error) { status.Text = error.Message; }
        finally { SetBusy(false); }
    }

    private void ExportBackup()
    {
        if (busy) return;
        var records = choices.Where(c => c.Item.Record is not null).Select(c => new
        {
            c.Item.Entry.Id, c.Item.Entry.Name, c.Item.Entry.Category, c.Item.Entry.JournalFolder, c.Item.Record
        }).ToArray();
        if (records.Length == 0) { status.Text = "No saved records to export."; return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON backup (*.json)|*.json", FileName = "munii-recovery.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            System.IO.File.WriteAllText(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(
                new { Created = DateTimeOffset.UtcNow, Records = records },
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            status.Text = $"Exported {records.Length} recovery records. Keep the file private.";
        }
        catch (Exception error) { status.Text = error.Message; }
    }

    private async Task RestoreSelected()
    {
        var items = choices.Where(c => c.Control.IsChecked == true && c.Item.CanRestore).Select(c => c.Item).ToArray();
        if (items.Length == 0) return;
        var message = $"Restore {items.Length} selected settings?\n\n" +
            string.Join("\n", items.Select(i => $"{i.Entry.Name}: {i.Entry.Display(i.Current!)} → {i.Entry.Display(i.Record!.Original)}"));
        if (MessageBox.Show(this, message, "Confirm restoration", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;
        SetBusy(true);
        try
        {
            var results = await Task.Run(() => service.Restore(items));
            var failures = results.Where(r => !r.Success).Select(r => r.Name + ": " + r.Message);
            await Refresh($"{results.Count(r => r.Success)} restored; {results.Count(r => !r.Success)} failed. " + string.Join("\n", failures));
        }
        finally { SetBusy(false); }
    }
}
