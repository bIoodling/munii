using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Munii;

static class Program
{
    static IEnumerable<string> Labels(DependencyObject node)
    {
        if (node is TextBlock text) yield return text.Text;
        if (node is FrameworkElement element)
        {
            yield return AutomationProperties.GetName(element);
            yield return AutomationProperties.GetHelpText(element);
            yield return element.ToolTip?.ToString() ?? "";
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (var label in Labels(VisualTreeHelper.GetChild(node, i)))
                yield return label;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--inspect-fortnite")
        {
            var config = GameConfigSetting.Available().Single(c => c.Game.Id == "fortnite");
            var original = config.Read();
            foreach (int fps in new[] { 60, 120, 165 })
            {
                string cap = fps.ToString("F6", System.Globalization.CultureInfo.InvariantCulture);
                var preview = config.Prepare(original, new Dictionary<string, string> { ["fps"] = cap });
                if (config.Inspect(preview).Single(f => f.Field.Id == "fps").Current != cap || config.Read() != original)
                    throw new Exception("Frame cap preview failed.");
                Console.WriteLine($"Verified {fps} FPS preview in memory");
            }
            BenchmarkTests.Run();
            return 0;
        }
        if (args.Length == 2 && args[0] == "--native-dns")
        {
            DnsConfigurationTests.Native(args[1]);
            return 0;
        }
        if (args.Length == 2 && args[0] == "--native-display")
        {
            TrialTests.Native(args[1]);
            return 0;
        }
        JournalTests.Run();
        PowerTests.Run();
        bool extended = args.Contains("--extended-native", StringComparer.Ordinal);
        PolicyTests.Run(extended);
        InputTests.Run(extended);
        RecoveryTests.Run();
        PresetTests.Run();
        TrialTests.Run();
        TopologyTests.Run();
        RegistryPolicyTests.Run();
        BatchTests.Run();
        ProcessTests.Run();
        BenchmarkTests.Run();
        NetworkTests.Run();
        DnsConfigurationTests.Validate();
        var inventory = HardwareInventory.Capture();
        if (!inventory.Any(card => card.Category == "Processor" && card.Detail.Contains("cores")) ||
            !inventory.Any(card => card.Category == "Memory modules"))
            throw new Exception("Hardware inventory did not report expected providers");
        Console.WriteLine("Passed hardware inventory provider queries");
        if (DisplayEngine.NativeModeSize != 220) throw new Exception("Incorrect native DEVMODE layout");
        foreach (var display in DisplayEngine.Monitors())
        {
            if (display.Current.Width <= 0 || display.Current.Height <= 0) throw new Exception("Invalid display geometry");
            var modes = DisplayEngine.Modes(display.Device);
            if (modes.Count > 0) DisplayEngine.Test(display.Device, modes[0]);
        }
        Console.WriteLine("Passed display enumeration and driver compatibility query");
        if (ControllerMonitor.Normalize(0, 0, 0.15) != (0d, 0d) ||
            ControllerMonitor.Normalize(short.MinValue, 0, 0.15) != (-1d, 0d) ||
            ControllerMonitor.Normalize(short.MaxValue, 0, 0.15) != (1d, 0d))
            throw new Exception("Controller deadzone normalization failed");
        for (uint slot = 0; slot < 4; slot++) ControllerMonitor.Read(slot);
        Console.WriteLine("Passed controller enumeration and deadzone math");
        var app = new Application();
        var window = new Shell(persistTheme: false);
        var release = typeof(Shell).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0];
        void Click(string name) => ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Check(bool about, string name)
        {
            window.UpdateLayout();
            string labels = string.Join("\n", Labels(window));
            if (window.Title != "munii tweaks" || labels.Contains(release) != about ||
                labels.Contains("Windows build") != about || labels.Contains("Processor") == about ||
                (!about && labels.Contains("Version", StringComparison.OrdinalIgnoreCase)))
                throw new Exception($"Unexpected UI content on {name}: {labels}");
            var image = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create($"out/ci/{name}.png");
            encoder.Save(file);
            Console.WriteLine($"Passed {name}");
        }
        window.ContentRendered += async (_, _) =>
        {
            try
            {
                for (int i = 0; i < 200 && !((Button)window.FindName("Action")).IsEnabled; i++)
                    await System.Threading.Tasks.Task.Delay(50);
                if (!Labels(window).Any(s => s.StartsWith("Updated at ")))
                    throw new Exception("Initial dashboard refresh did not finish");
                foreach (var theme in new[] { "dark", "light" })
                {
                    Check(false, theme + "-dashboard");
                    Click("Info");
                    Check(true, theme + "-about");
                    Click("Action");
                    Check(false, theme + "-return");
                    Click("Theme");
                    window.Width = window.MinWidth;
                    window.Height = window.MinHeight;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
                app.Shutdown(0);
            }
            catch (Exception error) { Console.Error.WriteLine(error); app.Shutdown(1); }
        };
        return app.Run(window);
    }
}
