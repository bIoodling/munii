using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Munii;

internal sealed class InputWindow : Window
{
    private bool busy;

    public InputWindow(Window owner, string title = "Keyboard and mouse", InputSetting[]? settings = null)
    {
        Owner = owner;
        Title = title;
        Width = 560;
        Height = 620;
        MinHeight = 360;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var stack = new StackPanel { Margin = new Thickness(28) };
        stack.Children.Add(new TextBlock { Text = Title, FontSize = 26, FontWeight = FontWeights.SemiBold });
        foreach (var setting in settings ?? InputSetting.All) stack.Children.Add(CreateCard(setting));
        Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Closing += (_, e) => e.Cancel = busy;
    }

    private Border CreateCard(InputSetting setting)
    {
        var journal = new ChangeJournal(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "munii", setting.Id));
        var panel = new StackPanel();
        var label = new TextBlock { Text = setting.Name, FontSize = 18, FontWeight = FontWeights.SemiBold };
        panel.Children.Add(label);
        panel.Children.Add(new TextBlock { Text = setting.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) });
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(status);
        var slider = new Slider
        {
            Minimum = setting.Minimum, Maximum = setting.Maximum, TickFrequency = 1,
            IsSnapToTickEnabled = true, Margin = new Thickness(0, 8, 0, 8)
        };
        System.Windows.Automation.AutomationProperties.SetName(slider, setting.Name);
        var selected = new TextBlock();
        slider.ValueChanged += (_, _) => selected.Text = $"Selected: {setting.Display(((int)slider.Value).ToString(CultureInfo.InvariantCulture))}";
        panel.Children.Add(slider);
        panel.Children.Add(selected);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var apply = new Button { Content = "Apply", Padding = new Thickness(16, 4, 16, 4) };
        var restore = new Button { Content = "Restore original", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(16, 4, 16, 4) };
        actions.Children.Add(apply);
        actions.Children.Add(restore);
        panel.Children.Add(actions);
        string current = "";
        void Refresh()
        {
            apply.IsEnabled = restore.IsEnabled = slider.IsEnabled = false;
            try
            {
                current = setting.Read();
                slider.Value = int.Parse(current, CultureInfo.InvariantCulture);
                selected.Text = $"Selected: {setting.Display(((int)slider.Value).ToString(CultureInfo.InvariantCulture))}";
                var saved = journal.Pending;
                status.Text = $"Current: {setting.Display(current)}" + (saved is null ? "" : $" • Saved original: {setting.Display(saved.Original)}");
                apply.IsEnabled = slider.IsEnabled = saved is null;
                restore.IsEnabled = saved is not null;
            }
            catch (Exception e) { status.Text = e.Message; }
        }
        async Task Change(Action action)
        {
            if (busy) return;
            busy = true;
            IsEnabled = false;
            try { await Task.Run(action); }
            catch (Exception e) { MessageBox.Show(this, e.Message, setting.Name, MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { Refresh(); IsEnabled = true; busy = false; }
        }
        apply.Click += async (_, _) =>
        {
            string desired = ((int)slider.Value).ToString(CultureInfo.InvariantCulture);
            if (desired == current) return;
            if (MessageBox.Show(this, $"Change {setting.Name} from {setting.Display(current)} to {setting.Display(desired)}?",
                "Confirm change", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                await Change(() => journal.Apply(setting, current, desired));
        };
        restore.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, $"Restore {setting.Name} to its saved original value?",
                "Confirm restoration", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                await Change(() => journal.Restore(setting));
        };
        Refresh();
        return new Border
        {
            Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(16),
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Owner.Resources["Line"], Background = (Brush)Owner.Resources["Panel"], Child = panel
        };
    }
}
