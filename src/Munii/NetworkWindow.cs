using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Munii;

internal sealed class NetworkWindow : Window
{
    private readonly ComboBox adapters = new() { MinWidth = 250, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock link = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox target = new() { MinWidth = 210, Margin = new Thickness(0, 7, 0, 7) };
    private readonly TextBox resolvers = new() { MinWidth = 260, Margin = new Thickness(0, 7, 0, 7) };
    private readonly TextBox hostname = new() { Text = "example.com", MinWidth = 210, Margin = new Thickness(0, 7, 0, 7) };
    private readonly TextBlock latency = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock mtu = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock dns = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly List<Button> actions = new();
    private readonly Button cancel = new() { Content = "Cancel test", Margin = new Thickness(0, 8, 0, 0), IsEnabled = false };
    private CancellationTokenSource? running;
    private PingRun? idle, loaded;
    private MtuResult? mtuResult;
    private IReadOnlyList<ResolverRun>? dnsResult;
    private string? dnsName;

    public NetworkWindow(Window owner)
    {
        Owner = owner;
        Title = "Network diagnostics";
        Width = 1000;
        Height = 760;
        MinWidth = 690;
        MinHeight = 480;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.Resources["Surface"];
        Foreground = (Brush)owner.Resources["Ink"];
        var root = new DockPanel { Margin = new Thickness(24) };
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Network", FontSize = 26, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "Measure your actual connection and local adapter. ICMP may be filtered. Tests use Windows routing and do not force a selected adapter.", TextWrapping = TextWrapping.Wrap });
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        var footer = new DockPanel();
        cancel.Click += (_, _) => running?.Cancel();
        DockPanel.SetDock(cancel, Dock.Right);
        footer.Children.Add(cancel);
        footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var stack = new StackPanel();
        var adapterCard = Card("Adapter");
        adapterCard.Children.Add(adapters);
        adapterCard.Children.Add(link);
        var adapterActions = new WrapPanel();
        adapterActions.Children.Add(Action("Refresh adapters", Load));
        adapterActions.Children.Add(Action("Sample traffic", SampleRate));
        adapterActions.Children.Add(Action("Configure IPv4 DNS", ConfigureDns));
        adapterActions.Children.Add(Action("Advanced adapter properties", () =>
        {
            if (adapters.SelectedItem is not NetworkLink selected || !Guid.TryParse(selected.Id, out var id))
                throw new InvalidOperationException("Select an available adapter.");
            new AdapterPropertyWindow(Owner, id).ShowDialog();
            return Task.CompletedTask;
        }));
        adapterCard.Children.Add(adapterActions);
        stack.Children.Add(Wrap(adapterCard));

        var pingCard = Card("Latency and loss");
        pingCard.Children.Add(new TextBlock { Text = "Target IP or hostname (default is the reported gateway)." });
        pingCard.Children.Add(target);
        var pingActions = new WrapPanel();
        pingActions.Children.Add(Action("Capture unloaded", () => Ping(false)));
        pingActions.Children.Add(Action("Capture while connection is loaded", () => Ping(true)));
        pingCard.Children.Add(pingActions);
        pingCard.Children.Add(latency);
        pingCard.Children.Add(new TextBlock { Text = "For loaded latency, run your usual download/upload separately during the second capture. This app does not automatically generate bandwidth load.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
        stack.Children.Add(Wrap(pingCard));

        var mtuCard = Card("IPv4 path MTU");
        mtuCard.Children.Add(new TextBlock { Text = "Tests the same target using Don't Fragment packets, up to the selected adapter's reported MTU (maximum 9000 bytes).", TextWrapping = TextWrapping.Wrap });
        mtuCard.Children.Add(Action("Probe path MTU", Mtu));
        mtuCard.Children.Add(mtu);
        stack.Children.Add(Wrap(mtuCard));

        var dnsCard = Card("DNS resolver comparison");
        dnsCard.Children.Add(new TextBlock { Text = "Resolver IP addresses, separated by spaces or commas" });
        dnsCard.Children.Add(resolvers);
        dnsCard.Children.Add(new TextBlock { Text = "Host name to query directly (A record)" });
        dnsCard.Children.Add(hostname);
        dnsCard.Children.Add(Action("Benchmark resolvers", Dns));
        dnsCard.Children.Add(dns);
        dnsCard.Children.Add(new TextBlock { Text = "Five direct queries per resolver. Resolver-side caching may influence results. DNS timing does not establish game-server latency.", TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(Wrap(dnsCard));
        stack.Children.Add(Action("Export diagnostics", Export));
        root.Children.Add(new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        adapters.SelectionChanged += async (_, _) => await ShowAdapter();
        Loaded += async (_, _) => await Load(CancellationToken.None);
        Closing += (_, e) => { if (running is not null) { running.Cancel(); e.Cancel = true; } };
    }

    private StackPanel Card(string title)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        return panel;
    }

    private Border Wrap(StackPanel panel) => new()
    {
        Child = panel, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
        BorderBrush = (Brush)Owner.Resources["Line"], Background = (Brush)Owner.Resources["Panel"],
        Padding = new Thickness(18), Margin = new Thickness(0, 12, 0, 0)
    };

    private Button Action(string label, Func<CancellationToken, Task> task)
    {
        var button = new Button { Content = label, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 6, 8, 6), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += async (_, _) => await Execute(task);
        actions.Add(button);
        return button;
    }

    private Button Action(string label, Func<Task> task) => Action(label, _ => task());

    private async Task Execute(Func<CancellationToken, Task> operation)
    {
        if (running is not null) return;
        using var token = new CancellationTokenSource();
        running = token;
        foreach (var action in actions) action.IsEnabled = false;
        adapters.IsEnabled = target.IsEnabled = resolvers.IsEnabled = hostname.IsEnabled = false;
        cancel.IsEnabled = true;
        try { status.Text = "Running…"; await operation(token.Token); status.Text = "Finished"; }
        catch (OperationCanceledException) { status.Text = "Cancelled"; }
        catch (Exception e) { status.Text = e.Message; }
        finally
        {
            running = null;
            foreach (var action in actions) action.IsEnabled = true;
            adapters.IsEnabled = target.IsEnabled = resolvers.IsEnabled = hostname.IsEnabled = true;
            cancel.IsEnabled = false;
        }
    }

    private async Task Load(CancellationToken token)
    {
        var selected = (adapters.SelectedItem as NetworkLink)?.Id;
        var inventory = await Task.Run(NetworkInventory.Read, token);
        adapters.ItemsSource = inventory;
        adapters.SelectedItem = inventory.FirstOrDefault(a => a.Id == selected) ?? inventory.FirstOrDefault();
        await ShowAdapter();
    }

    private async Task ShowAdapter()
    {
        if (adapters.SelectedItem is not NetworkLink selected)
        {
            link.Text = "No accessible Ethernet or Wi-Fi adapter.";
            return;
        }
        link.Text = $"{selected.Description} · {selected.Type} · {selected.State}\nLink rate: {(selected.Speed > 0 ? (selected.Speed / 1000000d).ToString("N0") + " Mbps" : "Unavailable")}\nIPv4 MTU: {selected.Ipv4Mtu?.ToString() ?? "Unavailable"} · IPv6 MTU: {selected.Ipv6Mtu?.ToString() ?? "Unavailable"}";
        if (selected.Type == "Wireless80211")
        {
            WifiQuality? wifi = null;
            try { wifi = await Task.Run(() => NetworkInventory.Wifi(selected)); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
            if ((adapters.SelectedItem as NetworkLink)?.Id != selected.Id) return;
            link.Text += wifi is null ? "\nWi-Fi quality unavailable (driver or location permission)" :
                $"\nSignal: {wifi.SignalPercent}% · Rx {wifi.ReceiveKbps / 1000d:N0} Mbps · Tx {wifi.TransmitKbps / 1000d:N0} Mbps";
        }
        if (string.IsNullOrWhiteSpace(target.Text)) target.Text = selected.Gateways.FirstOrDefault()?.ToString() ?? "";
        if (string.IsNullOrWhiteSpace(resolvers.Text)) resolvers.Text = string.Join(", ", selected.Dns.Take(4));
    }

    private Task ConfigureDns()
    {
        if (adapters.SelectedItem is not NetworkLink selected || !Guid.TryParse(selected.Id, out _) || selected.Ipv4Mtu is null)
            throw new InvalidOperationException("Select an available IPv4 adapter.");
        new DnsSettingsWindow(this, selected).ShowDialog();
        return Task.CompletedTask;
    }

    private async Task SampleRate()
    {
        if (adapters.SelectedItem is not NetworkLink selected) return;
        await ShowAdapter();
        var value = await NetworkInventory.SampleRate(selected.Id);
        link.Text += value is null ? "\nTraffic rate unavailable" :
            $"\nActual sampled traffic: download {value.ReceiveMbps:N2} Mbps · upload {value.SendMbps:N2} Mbps";
    }

    private Task Ping(bool loadedSample) => ExecutePing(loadedSample, running?.Token ?? CancellationToken.None);

    private async Task ExecutePing(bool loadedSample, CancellationToken token)
    {
        if (loadedSample && idle is null) throw new InvalidOperationException("Capture the unloaded baseline first.");
        IPAddress address = loadedSample ? IPAddress.Parse(idle!.Address) : await NetworkDiagnostics.Resolve(target.Text, token);
        var run = await NetworkDiagnostics.PingTest(address, 12, token);
        if (loadedSample) loaded = run; else { idle = run; loaded = null; }
        latency.Text = "Unloaded: " + Describe(idle!);
        if (loaded is not null)
        {
            latency.Text += "\nLoaded: " + Describe(loaded);
            if (idle!.Mean is double a && loaded.Mean is double b)
                latency.Text += $"\nMean loaded latency difference: {b - a:+0.0;-0.0;0.0} ms";
        }
    }

    private static string Describe(PingRun run) =>
        $"{run.Address} · {run.Received}/{run.Samples.Count} replies · loss {run.LossPercent:0.0}% · " +
        $"mean {Format(run.Mean)} · max {Format(run.Maximum)} · jitter {Format(run.Jitter)}";
    private static string Format(double? value) => value is double n ? $"{n:0.0} ms" : "Unavailable";

    private async Task Mtu(CancellationToken token)
    {
        var address = await NetworkDiagnostics.Resolve(target.Text, token);
        int cap = Math.Clamp((adapters.SelectedItem as NetworkLink)?.Ipv4Mtu ?? 1500, 576, 9000);
        mtuResult = await NetworkDiagnostics.ProbeMtu(address, cap, token);
        mtu.Text = $"Largest observed successful IP packet: {mtuResult.LargestSuccessfulIpPacket?.ToString() ?? "Unknown"} bytes\n" +
            $"Smallest observed too-big packet: {mtuResult.SmallestTooBigIpPacket?.ToString() ?? "Unknown"} bytes\n{mtuResult.Conclusion}";
    }

    private async Task Dns(CancellationToken token)
    {
        var addresses = resolvers.Text.Split(new[] { ' ', ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => IPAddress.TryParse(value, out var ip) ? ip : throw new ArgumentException("Resolvers must be valid IP addresses.")).ToArray();
        dnsName = DnsDiagnostics.Normalize(hostname.Text);
        dnsResult = await DnsDiagnostics.Benchmark(addresses, dnsName, token);
        dns.Text = string.Join("\n", dnsResult.Select(r => $"{r.Resolver} · {r.Received}/{r.Samples.Count} answers · mean {Format(r.Mean)}"));
    }

    private async Task Export()
    {
        var dialog = new SaveFileDialog { FileName = "munii-network-report.json", Filter = "JSON report (*.json)|*.json", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        await Task.Run(() =>
        {
            using var file = File.Create(dialog.FileName);
            JsonSerializer.Serialize(file, new { Unloaded = idle, Loaded = loaded, Mtu = mtuResult, DnsHostname = dnsName, Dns = dnsResult }, new JsonSerializerOptions { WriteIndented = true });
        });
    }
}
