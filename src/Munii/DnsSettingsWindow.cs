using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Munii;

internal sealed class DnsSettingsWindow : Window
{
    private readonly NetworkLink link;
    private readonly DnsSetting setting;
    private readonly ChangeJournal journal;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox source = new() { ItemsSource = new[] { "Automatic (DHCP)", "Manual IPv4 servers" }, Margin = new Thickness(0, 10, 0, 8) };
    private readonly TextBox addresses = new() { MinWidth = 260, Margin = new Thickness(0, 6, 0, 8) };
    private readonly Button apply = new() { Content = "Apply DNS", Padding = new Thickness(16, 8, 16, 8) };
    private readonly Button restore = new() { Content = "Restore original", Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(8, 0, 0, 0) };
    private bool busy;
    private string current = "";
    private ChangeRecord? record;

    public DnsSettingsWindow(Window owner, NetworkLink adapter)
    {
        link = adapter;
        setting = new DnsSetting(Guid.Parse(adapter.Id));
        journal = new ChangeJournal(System.IO.Path.Combine(SettingCatalog.Root, "network-recovery", setting.Id));
        Owner = owner;
        Title = "IPv4 DNS configuration";
        Width = 570;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = owner.Background;
        Foreground = owner.Foreground;
        var panel = new StackPanel { Margin = new Thickness(26) };
        panel.Children.Add(new TextBlock { Text = Title, FontSize = 25, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = link.Name + " · " + link.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) });
        panel.Children.Add(new TextBlock
        {
            Text = "Advanced · only this adapter's IPv4 DNS source/list changes. Administrator approval is required. Incorrect settings may prevent domain names from resolving; game traffic routing is separate.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(source);
        panel.Children.Add(new TextBlock { Text = "IPv4 resolver addresses (comma separated)" });
        panel.Children.Add(addresses);
        panel.Children.Add(status);
        var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(apply);
        buttons.Children.Add(restore);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += async (_, _) => await Refresh();
        source.SelectionChanged += (_, _) => addresses.IsEnabled = !busy && record is null && source.SelectedIndex == 1;
        apply.Click += async (_, _) => await Apply();
        restore.Click += async (_, _) => await Restore();
        Closing += (_, e) => e.Cancel = busy;
    }

    private async Task Refresh(string? message = null)
    {
        busy = true;
        source.IsEnabled = addresses.IsEnabled = apply.IsEnabled = restore.IsEnabled = false;
        try
        {
            var values = await Task.Run(() => (Current: setting.Read(), Record: journal.Pending));
            current = values.Current;
            record = values.Record;
            source.SelectedIndex = current == DnsConfiguration.Automatic ? 0 : 1;
            addresses.Text = current == DnsConfiguration.Automatic
                ? string.Join(",", link.Dns.Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
                : current;
            status.Text = (message is null ? "" : message + "\n") + "Current IPv4 DNS: " + current +
                (record is null ? "" : "\nSaved original: " + record.Original);
            source.IsEnabled = apply.IsEnabled = record is null;
            restore.IsEnabled = record is not null &&
                (current == record.Desired || current == record.Original || current == record.Previous);
        }
        catch (Exception e) { status.Text = e.Message; }
        finally { busy = false; addresses.IsEnabled = source.IsEnabled && source.SelectedIndex == 1; }
    }

    private async Task Apply()
    {
        string proposed;
        try { proposed = source.SelectedIndex == 0 ? DnsConfiguration.Automatic : DnsConfiguration.Normalize(addresses.Text); }
        catch (ArgumentException e) { status.Text = e.Message; return; }
        if (current == proposed) return;
        if (MessageBox.Show(this, $"Change {link.Name} IPv4 DNS from {current} to {proposed}? Windows may request elevation.",
            "Confirm DNS change", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        await Change(() => journal.Apply(setting, current, proposed));
    }

    private async Task Restore()
    {
        if (MessageBox.Show(this, "Restore the original IPv4 DNS source and servers?", "Confirm DNS restoration",
            MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Change(() => journal.Restore(setting, record));
    }

    private async Task Change(Action action)
    {
        busy = true;
        source.IsEnabled = addresses.IsEnabled = apply.IsEnabled = restore.IsEnabled = false;
        string message;
        try { await Task.Run(action); message = "DNS configuration verified."; }
        catch (Exception e) { message = e.Message; }
        await Refresh(message);
    }
}
