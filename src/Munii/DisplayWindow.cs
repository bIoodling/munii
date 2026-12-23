using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class DisplayWindow : Window
{
    private readonly ComboBox monitors = new();
    private readonly ComboBox modes = new();
    private readonly TextBlock details = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Canvas layout = new() { Height = 180 };
    private readonly Button refresh = new() { Content = "Refresh monitors", Padding = new Thickness(14, 8, 14, 8) };
    private readonly Button test = new() { Content = "Test selected mode", Padding = new Thickness(14, 8, 14, 8) };
    private bool busy;

    public DisplayWindow(Window owner)
    {
        Title = "Display";
        Owner = owner;
        Width = 680;
        Height = 620;
        MinWidth = 510;
        MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Foreground = (Brush)owner.Resources["Ink"];
        Background = (Brush)owner.Resources["Surface"];
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = "Display", FontSize = 26, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(layout);
        panel.Children.Add(new TextBlock { Text = "Connected display" });
        monitors.Margin = new Thickness(0, 6, 0, 12);
        panel.Children.Add(monitors);
        panel.Children.Add(details);
        panel.Children.Add(new TextBlock { Text = "Supported modes", Margin = new Thickness(0, 20, 0, 0) });
        modes.Margin = new Thickness(0, 6, 0, 12);
        panel.Children.Add(modes);
        var actions = new WrapPanel();
        actions.Children.Add(test);
        refresh.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(refresh);
        panel.Children.Add(actions);
        status.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(status);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Loaded += async (_, _) => await Load();
        refresh.Click += async (_, _) => await Load();
        monitors.SelectionChanged += async (_, _) => { if (!busy) await LoadModes(); };
        test.Click += async (_, _) => await Test();
        Closing += (_, e) => e.Cancel = busy;
        layout.SizeChanged += (_, _) => Draw();
    }

    private void Enable(bool enabled)
    {
        busy = !enabled;
        monitors.IsEnabled = modes.IsEnabled = test.IsEnabled = refresh.IsEnabled = enabled;
    }

    private async Task Load()
    {
        Enable(false);
        try
        {
            var displays = await Task.Run(DisplayEngine.Monitors);
            monitors.ItemsSource = displays;
            monitors.SelectedItem = displays.FirstOrDefault(d => d.Primary) ?? displays.FirstOrDefault();
            Draw();
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { Enable(true); }
        await LoadModes();
    }

    private void Draw()
    {
        layout.Children.Clear();
        if (monitors.ItemsSource is not System.Collections.Generic.IReadOnlyList<DisplayMonitor> displays || displays.Count == 0)
            return;
        double minX = displays.Min(d => d.X), minY = displays.Min(d => d.Y);
        double width = displays.Max(d => (double)d.X + d.Current.Width) - minX;
        double height = displays.Max(d => (double)d.Y + d.Current.Height) - minY;
        double scale = Math.Min(Math.Max(1, layout.ActualWidth - 20) / width, 160 / height);
        foreach (var display in displays)
        {
            var label = new TextBlock { Text = display.Name, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var card = new Border { Child = label, Width = display.Current.Width * scale, Height = display.Current.Height * scale,
                CornerRadius = new CornerRadius(7), Background = (Brush)Owner.Resources["Panel"],
                BorderBrush = (Brush)Owner.Resources[Equals(display, monitors.SelectedItem) ? "Ink" : "Line"],
                BorderThickness = new Thickness(2) };
            Canvas.SetLeft(card, (display.X - minX) * scale + 10);
            Canvas.SetTop(card, (display.Y - minY) * scale + 10);
            layout.Children.Add(card);
        }
    }

    private async Task LoadModes()
    {
        if (monitors.SelectedItem is not DisplayMonitor display)
        {
            details.Text = "No active display detected.";
            modes.ItemsSource = null;
            test.IsEnabled = false;
            return;
        }
        Enable(false);
        Draw();
        status.Text = "";
        details.Text = $"{display.Adapter}\nCurrent: {display.Current}\nDesktop position: {display.X}, {display.Y} · {display.Current.Bits} bpp";
        try
        {
            var available = await Task.Run(() => DisplayEngine.Modes(display.Device));
            modes.ItemsSource = available;
            modes.SelectedItem = available.FirstOrDefault(m => m == display.Current);
        }
        catch (Exception e) { status.Text = e.Message; modes.ItemsSource = null; }
        finally { Enable(true); test.IsEnabled = modes.Items.Count > 0; }
    }

    private async Task Test()
    {
        if (monitors.SelectedItem is not DisplayMonitor display || modes.SelectedItem is not DisplayMode mode) return;
        Enable(false);
        try
        {
            await Task.Run(() => DisplayEngine.Test(display.Device, mode));
            status.Text = $"Windows accepted {mode} in a non-changing compatibility test.";
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { Enable(true); }
    }
}
