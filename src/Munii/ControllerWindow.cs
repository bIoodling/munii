using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Munii;

internal sealed class ControllerWindow : Window
{
    private readonly ComboBox slot = new() { Margin = new Thickness(0, 12, 0, 10) };
    private readonly TextBlock status = new() { FontSize = 17 };
    private readonly TextBlock buttons = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) };
    private readonly Slider deadzone = new() { Minimum = 0, Maximum = 0.95, Value = 0.15, TickFrequency = 0.05, IsSnapToTickEnabled = true };
    private readonly TextBlock values = new() { FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 12, 0, 8) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(50) };

    public ControllerWindow(Window owner)
    {
        Owner = owner;
        Title = "Controller";
        Width = 560;
        Height = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var panel = new StackPanel { Margin = new Thickness(28) };
        panel.Children.Add(new TextBlock { Text = "Controller monitor", FontSize = 26, FontWeight = FontWeights.SemiBold });
        for (int i = 1; i <= 4; i++) slot.Items.Add($"Controller slot {i}");
        slot.SelectedIndex = 0;
        panel.Children.Add(slot);
        panel.Children.Add(status);
        panel.Children.Add(values);
        panel.Children.Add(buttons);
        panel.Children.Add(new TextBlock { Text = "Deadzone preview", Margin = new Thickness(0, 20, 0, 5) });
        System.Windows.Automation.AutomationProperties.SetName(deadzone, "Preview deadzone");
        panel.Children.Add(deadzone);
        panel.Children.Add(new TextBlock { Text = "Preview affects the displayed stick values only.", TextWrapping = TextWrapping.Wrap });
        Content = panel;
        timer.Tick += (_, _) => Update();
        Loaded += (_, _) => { Update(); timer.Start(); };
        Closed += (_, _) => timer.Stop();
    }

    private void Update()
    {
        try
        {
            var state = ControllerMonitor.Read((uint)slot.SelectedIndex);
            if (state is null)
            {
                status.Text = "Connect an XInput-compatible controller";
                values.Text = buttons.Text = "";
                return;
            }
            status.Text = "Connected";
            var gamepad = state.Value;
            var left = ControllerMonitor.Normalize(gamepad.LeftX, gamepad.LeftY, deadzone.Value);
            var right = ControllerMonitor.Normalize(gamepad.RightX, gamepad.RightY, deadzone.Value);
            values.Text = $"Left stick    {left.X,6:0.00}  {left.Y,6:0.00}\nRight stick   {right.X,6:0.00}  {right.Y,6:0.00}\nTriggers      {gamepad.LeftTrigger / 255d,6:0.00}  {gamepad.RightTrigger / 255d,6:0.00}";
            buttons.Text = "Pressed: " + (gamepad.Pressed == 0 ? "None" : gamepad.Pressed.ToString());
        }
        catch (Exception e)
        {
            status.Text = e.Message;
            values.Text = buttons.Text = "";
            timer.Stop();
        }
    }
}
