using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class ConfirmationWindow : Window
{
    public ConfirmationWindow(Window owner, IReadOnlyList<PendingChange> changes, string detail)
    {
        Owner = owner;
        Title = "Apply tweaks";
        Width = 650;
        Height = 510;
        MinWidth = 540;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = owner.Background;
        Foreground = owner.Foreground;
        var panel = new DockPanel { Margin = new Thickness(24) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(new TextBlock { Text = "Apply tweaks", FontSize = 26, FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock { Text = $"{changes.Count} changes · {string.Join(", ", changes.Select(c => c.Entry.Category).Distinct())}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) });
        header.Children.Add(new TextBlock { Text = $"{changes.Count(c => c.Entry.Risk == "Advanced")} advanced · {changes.Count(c => c.Entry.Risk == "Extreme")} extreme", TextWrapping = TextWrapping.Wrap });
        header.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(20, 8, 20, 8) };
        var apply = new Button { Content = "Apply changes", Padding = new Thickness(20, 8, 20, 8), Margin = new Thickness(8, 0, 0, 0) };
        apply.Click += (_, _) => DialogResult = true;
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        DockPanel.SetDock(actions, Dock.Bottom);
        panel.Children.Add(actions);
        var items = new StackPanel();
        foreach (var change in changes)
        {
            items.Children.Add(new TextBlock { Text = change.Entry.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            items.Children.Add(new TextBlock { Text = $"{change.Entry.Display(change.Expected)} → {change.Entry.Display(change.Desired)}", TextWrapping = TextWrapping.Wrap });
        }
        panel.Children.Add(new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
    }
}
