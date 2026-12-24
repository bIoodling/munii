using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class AudioWindow : ModuleWindow
{
    public AudioWindow(Window owner) : base(owner, "Audio", "Playback and capture devices, Core Audio levels, application mixer and audio engine diagnostics.")
    {
        Loaded += async (_, _) => await Run(Load);
    }

    private async Task Load()
    {
        Cards.Children.Clear();
        var overview = Card("Audio controls");
        Detail(overview, "The engine period is reported by Windows. Actual end-to-end latency depends on the device, stream mode, processing and application.");
        Action(overview, "Refresh endpoints and peak sample", Load);
        Action(overview, "Windows sound settings", () => { OpenSettings("ms-settings:sound"); return Task.CompletedTask; });
        Action(overview, "Windows volume mixer", () => { OpenSettings("ms-settings:apps-volume"); return Task.CompletedTask; });
        Detail(overview, "For device-specific enhancements, spatial audio, default endpoint selection and supported format changes, use the Windows sound settings.");
        var endpoints = await Task.Run(AudioSetting.Capture);
        if (endpoints.Count == 0) Detail(overview, "No active endpoint available.");
        foreach (var endpoint in endpoints)
        {
            var card = Card(endpoint.Name);
            Detail(card, endpoint.Description);
            foreach (var control in endpoint.Controls) AddControl(card, control);
            if (endpoint.Sessions.Count > 0)
            {
                var mixer = Card(endpoint.Name + " · Applications");
                Detail(mixer, "Application controls require one identifiable audio session. Start playback first if your app is missing.");
                foreach (var group in endpoint.Sessions.GroupBy(control => control.Target.Session))
                {
                    var name = new TextBlock { Text = group.First().Target.Name, FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, 10, 0, 5) };
                    mixer.Children.Add(name);
                    foreach (var control in group) AddControl(mixer, control);
                }
            }
        }
    }

    private void AddControl(Panel panel, AudioControl control)
    {
        var setting = new AudioSetting(control.Target);
        string Unit() => control.Target.Session is null ? " dB" : "%";
        if (control.Target.Kind == "mute")
        {
            var mute = new CheckBox { Content = "Mute", IsChecked = control.Current == "Muted",
                Foreground = Foreground, Margin = new Thickness(0, 8, 0, 2) };
            panel.Children.Add(mute);
            Action(panel, "Apply mute state", async () =>
            {
                await Apply(setting, control.Current, mute.IsChecked == true ? "Muted" : "Unmuted");
            });
            return;
        }
        var label = new TextBlock { Text = control.Current + Unit(), Margin = new Thickness(0, 4, 0, 4) };
        panel.Children.Add(label);
        var slider = new Slider
        {
            Minimum = control.Minimum, Maximum = control.Maximum,
            Value = double.Parse(control.Current, CultureInfo.InvariantCulture),
            TickFrequency = control.Increment, SmallChange = control.Increment,
            LargeChange = control.Increment * 5, IsSnapToTickEnabled = true,
            Margin = new Thickness(0, 5, 0, 5)
        };
        slider.ValueChanged += (_, _) => label.Text = slider.Value.ToString("0.###", CultureInfo.InvariantCulture) + Unit();
        panel.Children.Add(slider);
        Action(panel, "Apply level", async () =>
        {
            double value = slider.Value;
            if (control.Target.Session is null && value > 0)
                throw new InvalidOperationException("Positive amplifier gain must be configured in the device's own control panel.");
            await Apply(setting, control.Current, value.ToString("0.###", CultureInfo.InvariantCulture));
        });
    }

    private async Task Apply(AudioSetting setting, string expected, string desired)
    {
        if (expected == desired) return;
        var entry = setting.Entry;
        if (MessageBox.Show(this, $"Apply {entry.Name}? Audio may change immediately. The original value will be saved for restoration.",
            "Apply audio change", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Task.Run(() =>
        {
            setting.Remember();
            var journal = entry.Journal(SettingCatalog.Root);
            var record = journal.Pending;
            if (record is null) journal.Apply(setting, expected, desired);
            else journal.Replace(setting, expected, desired, record);
        });
        await Load();
    }
}
