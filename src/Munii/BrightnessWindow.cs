using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class BrightnessWindow : Window
{
    private readonly ComboBox monitors = new() { Margin = new Thickness(0, 12, 0, 8) };
    private readonly ComboBox levels = new() { Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button apply = new() { Content = "Try brightness", Padding = new Thickness(16, 8, 16, 8) };
    private readonly Button refresh = new() { Content = "Refresh", Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(8, 0, 0, 0) };
    private bool busy;

    public BrightnessWindow(Window owner)
    {
        Owner = owner;
        Title = "Display brightness";
        Width = 530;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = owner.Background;
        Foreground = owner.Foreground;
        var content = new StackPanel { Margin = new Thickness(24) };
        content.Children.Add(new TextBlock { Text = Title, FontSize = 26, FontWeight = FontWeights.SemiBold });
        content.Children.Add(new TextBlock { Text = "Windows brightness controls for compatible active displays. Adaptive brightness, power policy or the driver may change the level later.", TextWrapping = TextWrapping.Wrap });
        content.Children.Add(monitors);
        content.Children.Add(new TextBlock { Text = "Brightness level (%)" });
        content.Children.Add(levels);
        content.Children.Add(status);
        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(apply);
        buttons.Children.Add(refresh);
        content.Children.Add(buttons);
        Content = content;
        Loaded += async (_, _) => await Load();
        refresh.Click += async (_, _) => await Load();
        monitors.SelectionChanged += (_, _) => UpdateLevels();
        levels.SelectionChanged += (_, _) => UpdateApply();
        apply.Click += async (_, _) => await Change();
        Closing += (_, e) => e.Cancel = busy;
    }

    private void Enable(bool enabled)
    {
        busy = !enabled;
        monitors.IsEnabled = levels.IsEnabled = refresh.IsEnabled = enabled;
        UpdateApply();
    }

    private void UpdateApply() => apply.IsEnabled = !busy && monitors.SelectedItem is BrightnessMonitor monitor &&
        levels.SelectedItem is byte level && monitor.Current != level;

    private void UpdateLevels()
    {
        if (monitors.SelectedItem is BrightnessMonitor monitor)
        {
            levels.ItemsSource = monitor.Levels.Where(l => l >= 10).ToArray();
            levels.SelectedItem = monitor.Current;
            status.Text = $"Current: {monitor.Current}%";
        }
        else
        {
            levels.ItemsSource = null;
            status.Text = "No active WMI brightness-capable monitor was detected.";
        }
        UpdateApply();
    }

    private async Task Load()
    {
        Enable(false);
        try
        {
            var items = await Task.Run(BrightnessSetting.Available);
            monitors.ItemsSource = items;
            monitors.SelectedItem = items.FirstOrDefault();
            UpdateLevels();
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { Enable(true); }
    }

    private async Task Change()
    {
        if (monitors.SelectedItem is not BrightnessMonitor monitor || levels.SelectedItem is not byte level) return;
        if (MessageBox.Show(this, $"Try brightness {level}%? The original level returns automatically without confirmation. Restore a previous munii change through Recovery before applying another.",
            "Confirm brightness", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        Enable(false);
        Guid token = Guid.Empty;
        try
        {
            token = await Task.Run(() => DisplayTrial.StartBrightness(monitor, level));
            var state = await DisplayTrial.Wait(token, s => s.Phase is "ready" or "failed" or "finished", TimeSpan.FromSeconds(15));
            if (state.Phase == "ready")
            {
                bool keep = new DisplayConfirmWindow(this, state.DeadlineUtc).ShowDialog() == true;
                if (keep) DisplayTrial.Confirm(token); else DisplayTrial.Cancel(token);
                state = await DisplayTrial.Wait(token, s => s.Phase is "failed" or "finished", TimeSpan.FromSeconds(30));
            }
            await Load();
            status.Text = state.Message;
        }
        catch (Exception e)
        {
            if (token != Guid.Empty)
            {
                try { DisplayTrial.Cancel(token); } catch (System.IO.IOException) { }
            }
            status.Text = e.Message;
        }
        finally { Enable(true); }
    }
}
