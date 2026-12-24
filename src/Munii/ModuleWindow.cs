using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal abstract class ModuleWindow : Window
{
    protected readonly StackPanel Cards = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private bool busy;

    protected ModuleWindow(Window owner, string title, string description)
    {
        Owner = owner;
        Title = title;
        Width = 950;
        Height = 700;
        MinWidth = 620;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        var root = new DockPanel { Margin = new Thickness(24) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        header.Children.Add(new TextBlock { Text = title, FontSize = 30, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)owner.Resources["Muted"] });
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);
        root.Children.Add(new ScrollViewer { Content = Cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    protected StackPanel Card(string title)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        Cards.Children.Add(new Border { Child = panel, Padding = new Thickness(18), Margin = new Thickness(0, 0, 0, 12),
            CornerRadius = new CornerRadius(12), BorderBrush = (Brush)Owner.Resources["Line"],
            Background = (Brush)Owner.Resources["Panel"], BorderThickness = new Thickness(1) });
        return panel;
    }

    protected static void Detail(Panel panel, string value) =>
        panel.Children.Add(new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 5) });

    protected void Action(Panel panel, string label, Func<Task> execute)
    {
        var button = new Button { Content = label, Padding = new Thickness(14, 7, 14, 7),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 6, 6) };
        button.Click += async (_, _) => await Run(execute);
        panel.Children.Add(button);
    }

    protected async Task Run(Func<Task> execute)
    {
        if (busy) return;
        busy = true;
        Cards.IsEnabled = false;
        status.Text = "Working…";
        try { await execute(); status.Text = "Ready"; }
        catch (Exception e) { status.Text = e.Message; }
        finally { busy = false; Cards.IsEnabled = true; }
    }

    protected void Change(SettingEntry entry, string expected, string desired)
    {
        if (expected == desired) return;
        if (MessageBox.Show(this, $"Apply {entry.Name}? The original value will be saved for restoration.",
            "Apply change", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        var journal = entry.Journal(SettingCatalog.Root);
        var previous = journal.Pending;
        if (previous is null) journal.Apply(entry.Setting, expected, desired);
        else journal.Replace(entry.Setting, expected, desired, previous);
    }

    protected static void OpenSettings(string uri) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
}
