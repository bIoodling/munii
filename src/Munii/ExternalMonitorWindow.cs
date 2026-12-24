using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class ExternalMonitorWindow : ModuleWindow
{
    public ExternalMonitorWindow(Window owner) : base(owner, "External monitor controls",
        "Physical brightness and contrast via monitor-reported DDC/CI controls.")
    {
        Loaded += async (_, _) => await Run(Load);
    }

    private async Task Load()
    {
        Cards.Children.Clear();
        var top = Card("Monitor adjustments");
        Detail(top, "Monitor firmware support varies. Only uniquely identified displays whose capability and read operations succeed are listed. Keep the monitor's own controls accessible during a test.");
        Detail(top, "Every change starts a separate timed recovery process. An unconfirmed change is restored after 20 seconds. Existing saved changes must be restored before starting another test of the same control.");
        Action(top, "Refresh physical controls", Load);
        var controls = await Task.Run(DdcSetting.Available);
        if (controls.Count == 0) Detail(top, "No unambiguous monitor exposed readable DDC/CI brightness or contrast.");
        foreach (var group in controls.GroupBy(control => control.Name))
        {
            var card = Card(group.Key);
            foreach (var control in group)
            {
                Detail(card, $"{control.Kind}: {control.Current} (monitor range {control.Minimum}–{control.Maximum})");
                var slider = new Slider { Minimum = control.TrialMinimum, Maximum = control.Maximum,
                    Value = Math.Clamp(control.Current, control.TrialMinimum, control.Maximum),
                    IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 5 };
                var value = new TextBlock { Text = $"Selected: {slider.Value:0}", Margin = new Thickness(0, 4, 0, 4) };
                slider.ValueChanged += (_, _) => value.Text = $"Selected: {slider.Value:0}";
                card.Children.Add(slider);
                card.Children.Add(value);
                Action(card, "Test " + control.Kind.ToLowerInvariant(), async () =>
                {
                    uint desired = checked((uint)Math.Round(slider.Value));
                    if (desired == control.Current) return;
                    if (MessageBox.Show(this,
                        $"Test {control.Kind.ToLowerInvariant()} at {desired}? The previous monitor value returns unless confirmed.",
                        "Confirm physical monitor test", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                    Guid token = Guid.Empty;
                    try
                    {
                        token = await Task.Run(() => DisplayTrial.StartDdc(control, desired));
                        var state = await DisplayTrial.Wait(token, s => s.Phase is "ready" or "finished" or "failed", TimeSpan.FromSeconds(20));
                        if (state.Phase == "ready")
                        {
                            if (new DisplayConfirmWindow(this, state.DeadlineUtc).ShowDialog() == true) DisplayTrial.Confirm(token);
                            else DisplayTrial.Cancel(token);
                            state = await DisplayTrial.Wait(token, s => s.Phase is "finished" or "failed", TimeSpan.FromSeconds(30));
                        }
                        if (state.Phase == "failed") throw new InvalidOperationException(state.Message);
                        MessageBox.Show(this, state.Message, "Monitor test", MessageBoxButton.OK, MessageBoxImage.Information);
                        await Load();
                    }
                    catch
                    {
                        if (token != Guid.Empty)
                        {
                            try { DisplayTrial.Cancel(token); }
                            catch (System.IO.IOException) { }
                        }
                        throw;
                    }
                });
            }
        }
    }
}
