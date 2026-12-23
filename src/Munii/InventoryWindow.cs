using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class InventoryWindow : Window
{
    private readonly WrapPanel cards = new();
    private readonly TextBlock status = new();
    private readonly Button refresh = new() { Content = "Refresh", Padding = new Thickness(16, 8, 16, 8) };
    private readonly ScrollViewer scroll;
    private bool closed;

    public InventoryWindow(Window owner)
    {
        Owner = owner;
        Title = "Hardware";
        Width = 1080;
        Height = 700;
        MinWidth = 680;
        MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var panel = new DockPanel { Margin = new Thickness(25) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(refresh, Dock.Right);
        top.Children.Add(refresh);
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Hardware", FontSize = 26, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(status);
        top.Children.Add(heading);
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        scroll = new ScrollViewer { Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(scroll);
        Content = panel;
        Loaded += async (_, _) => await Load();
        refresh.Click += async (_, _) => await Load();
        Closed += (_, _) => closed = true;
        scroll.SizeChanged += (_, _) => ResizeCards();
    }

    private void ResizeCards()
    {
        double width = Math.Max(1, scroll.ViewportWidth);
        int columns = width >= 900 ? 3 : 2;
        foreach (Border card in cards.Children) card.Width = Math.Max(180, width / columns - 14);
    }

    private async Task Load()
    {
        refresh.IsEnabled = false;
        status.Text = "Reading hardware providers…";
        try
        {
            var data = await Task.Run(HardwareInventory.Capture);
            if (closed) return;
            cards.Children.Clear();
            foreach (var item in data)
            {
                var content = new StackPanel();
                content.Children.Add(new TextBlock { Text = item.Category, FontSize = 17, FontWeight = FontWeights.SemiBold });
                content.Children.Add(new TextBlock { Text = item.Detail, Margin = new Thickness(0, 9, 0, 0), TextWrapping = TextWrapping.Wrap });
                cards.Children.Add(new Border
                {
                    Child = content, Padding = new Thickness(16), MinHeight = 120, Margin = new Thickness(6),
                    Background = (Brush)Owner.Resources["Panel"], BorderBrush = (Brush)Owner.Resources["Line"],
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13)
                });
            }
            ResizeCards();
            status.Text = $"Updated at {DateTime.Now:t}";
        }
        catch (Exception e) { if (!closed) status.Text = e.Message; }
        finally { if (!closed) refresh.IsEnabled = true; }
    }
}
