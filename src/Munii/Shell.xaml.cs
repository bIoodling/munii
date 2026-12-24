using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Munii;

public partial class Shell : Window
{
    private static readonly string ThemeFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "munii", "theme.txt");

    private bool light, about, refreshing;
    private readonly DispatcherTimer liveTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private Snapshot? latest;
    private string snapshotStatus = "Reading system information…";
    private readonly bool persist;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--display-trial" && Guid.TryParseExact(args[1], "N", out var token))
            return DisplayTrial.Run(token);
        return new Application().Run(new Shell());
    }

    public Shell(bool persistTheme = true)
    {
        persist = persistTheme;
        InitializeComponent();
        if (persist)
        {
            try { light = File.ReadAllText(ThemeFile) == "light"; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        ApplyPalette();
        liveTimer.Tick += async (_, _) => { if (!about && IsVisible) await RefreshAsync(); };
        Closed += (_, _) => liveTimer.Stop();
        Navigate(false);
        Loaded += async (_, _) => await RefreshAsync();
        StateChanged += (_, _) =>
        {
            bool full = WindowState == WindowState.Maximized;
            Frame.Margin = full ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            SizeButton.Content = full ? "\uE923" : "\uE922";
            AutomationProperties.SetName(SizeButton, full ? "Restore" : "Maximise");
        };
        PreviewKeyDown += (_, e) =>
        {
            if (about && e.Key == Key.Escape)
            {
                Navigate(false);
                Home.Focus();
                e.Handled = true;
            }
        };
    }

    private void ApplyPalette()
    {
        void Set(string key, byte value) =>
            Resources[key] = new SolidColorBrush(Color.FromRgb(value, value, value));
        Set("Surface", light ? (byte)255 : (byte)0);
        Set("Panel", light ? (byte)249 : (byte)15);
        Set("Line", light ? (byte)215 : (byte)48);
        Set("Ink", light ? (byte)10 : (byte)250);
        Set("Muted", light ? (byte)85 : (byte)185);
        Set("Hover", light ? (byte)228 : (byte)43);
        Theme.Content = light ? "\uE708" : "\uE706";
        Theme.ToolTip = light ? "Use dark theme" : "Use light theme";
    }

    private void SwitchTheme(object sender, RoutedEventArgs args)
    {
        light = !light;
        ApplyPalette();
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ThemeFile)!);
            File.WriteAllText(ThemeFile, light ? "light" : "dark");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Theme changed for this session only";
        }
    }

    private void Navigate(bool showAbout)
    {
        about = showAbout;
        LiveMonitor.Visibility = about ? Visibility.Collapsed : Visibility.Visible;
        Home.SetResourceReference(BackgroundProperty, about ? "Surface" : "Hover");
        Info.SetResourceReference(BackgroundProperty, about ? "Hover" : "Surface");
        Page.Content = null;
        Page.ContentTemplate = (DataTemplate)Resources[about ? "AboutPage" : "Overview"];
        if (about)
        {
            var assembly = typeof(Shell).Assembly;
            var release = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion.Split('+')[0] ?? assembly.GetName().Version?.ToString();
            Page.Content = new
            {
                Release = $"Version {release}",
                OperatingSystem = $"Windows build {Environment.OSVersion.Version.Build}"
            };
        }
        else
        {
            Page.Content = latest ?? new Snapshot("…", "…", "…", "…", "…", "…", "…", "…");
        }
        Scroll.ScrollToTop();
        Action.Content = about ? "Back to dashboard" : "Refresh";
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        Status.Text = about ? "About" : snapshotStatus;
        Action.IsEnabled = about || !refreshing;
    }

    private async Task RefreshAsync()
    {
        if (refreshing) return;
        refreshing = true;
        snapshotStatus = "Reading system information…";
        UpdateStatus();
        try
        {
            latest = await Task.Run(Snapshot.Capture);
            snapshotStatus = $"Updated at {DateTime.Now:t}";
            if (!about) Page.Content = latest;
        }
        catch (Exception e) { snapshotStatus = "System information unavailable: " + e.Message; }
        finally
        {
            refreshing = false;
            UpdateStatus();
        }
    }

    private void ToggleLiveMonitoring(object sender, RoutedEventArgs args)
    {
        if (LiveMonitor.IsChecked == true) liveTimer.Start();
        else liveTimer.Stop();
    }

    private async void FooterAction(object sender, RoutedEventArgs args)
    {
        if (about) Navigate(false);
        else await RefreshAsync();
    }

    private void ShowMouseDiagnostics(object sender, RoutedEventArgs args) => new MouseDiagnosticsWindow(this).ShowDialog();
    private void ShowCustomPresets(object sender, RoutedEventArgs args) => new CustomPresetWindow(this).ShowDialog();
    private void ShowCpu(object sender, RoutedEventArgs args) => new CpuWindow(this).ShowDialog();
    private void ShowNativeDesktop(object sender, RoutedEventArgs args) => new NativeDesktopWindow(this).ShowDialog();
    private void ShowProcessProfiles(object sender, RoutedEventArgs args) => new ProcessProfileWindow(this).ShowDialog();
    private void ShowMemory(object sender, RoutedEventArgs args) => new MemoryWindow(this).ShowDialog();
    private void ShowStorage(object sender, RoutedEventArgs args) => new StorageWindow(this).ShowDialog();
    private void ShowStartup(object sender, RoutedEventArgs args) => new StartupWindow(this).ShowDialog();
    private void ShowGames(object sender, RoutedEventArgs args) => new GamesWindow(this).ShowDialog();
    private void ShowAudio(object sender, RoutedEventArgs args) => new AudioWindow(this).ShowDialog();
    private void ShowGpu(object sender, RoutedEventArgs args) => new GpuWindow(this).ShowDialog();
    private void ShowHardware(object sender, RoutedEventArgs args) => new InventoryWindow(this).ShowDialog();
    private void ShowDisplay(object sender, RoutedEventArgs args) => new DisplayWindow(this).ShowDialog();
    private void ShowNetwork(object sender, RoutedEventArgs args) => new NetworkWindow(this).ShowDialog();
    private void ShowBenchmark(object sender, RoutedEventArgs args) => new BenchmarkWindow(this).ShowDialog();
    private void ShowProcesses(object sender, RoutedEventArgs args) => new ProcessWindow(this).ShowDialog();
    private void ShowRecovery(object sender, RoutedEventArgs args) => new RecoveryWindow(this).ShowDialog();
    private void ShowWindowsPolicies(object sender, RoutedEventArgs args) => new WindowsPolicyWindow(this).ShowDialog();
    private void ShowDesktop(object sender, RoutedEventArgs args) => new InputWindow(this, "Desktop effects", InputSetting.Desktop).ShowDialog();
    private void ShowController(object sender, RoutedEventArgs args) => new ControllerWindow(this).ShowDialog();
    private void ShowInputs(object sender, RoutedEventArgs args) => new InputWindow(this).ShowDialog();
    private void ShowPolicies(object sender, RoutedEventArgs args) => new PolicyWindow(this).ShowDialog();
    private void ShowPresets(object sender, RoutedEventArgs args) => new RecommendedPresetWindow(this, (sender as FrameworkElement)?.Tag as string ?? "Balanced").ShowDialog();
    private void ShowPowerPresets(object sender, RoutedEventArgs args) => new PresetWindow(this).ShowDialog();
    private void ShowPower(object sender, RoutedEventArgs args) => new PowerWindow(this).ShowDialog();
    private void ShowAbout(object sender, RoutedEventArgs args) => Navigate(true);
    private void ShowHome(object sender, RoutedEventArgs args) => Navigate(false);
    private void Minimise(object sender, RoutedEventArgs args) => WindowState = WindowState.Minimized;
    private void ResizeWindow(object sender, RoutedEventArgs args) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void ExitApp(object sender, RoutedEventArgs args) => Close();
}
