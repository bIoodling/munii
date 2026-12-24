using System;
using System.Threading.Tasks;
using System.Windows;

namespace Munii;

internal sealed class ScalingWindow : ModuleWindow
{
    private readonly DisplayMonitor original;
    public ScalingWindow(Window owner, DisplayMonitor monitor) : base(owner, "Display scaling",
        "Test the reported Windows display-path scaling without changing the selected desktop resolution.")
    {
        original = monitor;
        Loaded += async (_, _) => await Run(Load);
    }

    private async Task Load()
    {
        Cards.Children.Clear();
        var card = Card(original.Name);
        Detail(card, "Scaling is offered for a single active display path with differing desktop and signal resolutions, and only when the saved scaling and current scaling match. Select a compatible lower desktop resolution in Display first.");
        Detail(card, "Every scaling change uses driver validation, independent timed reversal and saved-state verification. A display that receives the desktop resolution directly may perform scaling internally.");
        Action(card, "Refresh", Load);
        Action(card, "Open Windows display settings", () => { OpenSettings("ms-settings:display"); return Task.CompletedTask; });
        if (original.Identity is null)
        {
            Detail(card, "The monitor does not expose a unique persistent identity.");
            return;
        }
        var monitor = await Task.Run(() => new DisplaySetting(DisplaySetting.Identifier(original)).Resolve());
        try { Detail(card, await Task.Run(() => DisplayPaths.Describe(monitor))); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { Detail(card, e.Message); }
        ScalingControl? available;
        try { available = await Task.Run(() => ScalingSetting.Available(monitor)); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { Detail(card, e.Message); return; }
        if (available is null)
        {
            Detail(card, "No compatible scaling transformation is exposed for this path.");
            return;
        }
        foreach (uint desired in available.Options)
        {
            Action(card, "Test " + DisplayPaths.ScalingName(desired), async () =>
            {
                if (MessageBox.Show(this, $"Test {DisplayPaths.ScalingName(desired)} scaling? The original scaling returns unless confirmed.",
                    "Confirm scaling test", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                Guid token = Guid.Empty;
                try
                {
                    token = await Task.Run(() => DisplayTrial.StartScaling(available, desired));
                    var state = await DisplayTrial.Wait(token, s => s.Phase is "ready" or "finished" or "failed", TimeSpan.FromSeconds(20));
                    if (state.Phase == "ready")
                    {
                        if (new DisplayConfirmWindow(this, state.DeadlineUtc).ShowDialog() == true) DisplayTrial.Confirm(token);
                        else DisplayTrial.Cancel(token);
                        state = await DisplayTrial.Wait(token, s => s.Phase is "finished" or "failed", TimeSpan.FromSeconds(30));
                    }
                    if (state.Phase == "failed") throw new InvalidOperationException(state.Message);
                    MessageBox.Show(this, state.Message, "Scaling test", MessageBoxButton.OK, MessageBoxImage.Information);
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
