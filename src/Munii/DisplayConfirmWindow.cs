using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Munii;

internal sealed class DisplayConfirmWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly TextBlock clock = new() { FontSize = 24, FontWeight = FontWeights.SemiBold };
    private readonly DateTime deadline;
    private bool finished;

    public DisplayConfirmWindow(Window owner, DateTime deadlineUtc)
    {
        deadline = deadlineUtc;
        Owner = owner;
        Title = "Keep display mode?";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = owner.Background;
        Foreground = owner.Foreground;
        var content = new StackPanel { Margin = new Thickness(24) };
        content.Children.Add(new TextBlock { Text = "Is the display working?", FontSize = 23, FontWeight = FontWeights.SemiBold });
        content.Children.Add(new TextBlock { Text = "The original mode will return automatically unless you keep this change.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 8) });
        content.Children.Add(clock);
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        var revert = new Button { Content = "Restore original", IsCancel = true, Padding = new Thickness(14, 7, 14, 7) };
        var keep = new Button { Content = "Keep mode", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(10, 0, 0, 0) };
        keep.Click += (_, _) => { if (!finished && DateTime.UtcNow < deadline) { finished = true; DialogResult = true; } };
        buttons.Children.Add(revert);
        buttons.Children.Add(keep);
        content.Children.Add(buttons);
        Content = content;
        timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => { Tick(); if (!finished) timer.Start(); revert.Focus(); };
        Closed += (_, _) => timer.Stop();
    }

    private void Tick()
    {
        double seconds = Math.Max(0, Math.Ceiling((deadline - DateTime.UtcNow).TotalSeconds));
        clock.Text = $"{seconds:0} seconds";
        if (seconds == 0 && !finished)
        {
            finished = true;
            DialogResult = false;
        }
    }
}
