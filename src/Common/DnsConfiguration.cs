using System;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Munii;

internal static class DnsConfiguration
{
    public const string Automatic = "automatic";

    [StructLayout(LayoutKind.Sequential)]
    private struct Settings
    {
        public uint Version;
        public ulong Flags;
        public IntPtr Domain, NameServer, SearchList;
        public uint RegistrationEnabled, RegisterAdapterName, EnableLlmnr, QueryAdapterName;
        public IntPtr ProfileNameServer;
    }

    [DllImport("iphlpapi.dll")]
    private static extern uint GetInterfaceDnsSettings(Guid id, ref Settings settings);
    [DllImport("iphlpapi.dll")]
    private static extern uint SetInterfaceDnsSettings(Guid id, ref Settings settings);
    [DllImport("iphlpapi.dll")]
    private static extern void FreeInterfaceDnsSettings(ref Settings settings);

    private static void Check(uint code)
    {
        if (code != 0) throw new Win32Exception((int)code);
    }

    public static string Normalize(string state)
    {
        if (state == Automatic) return Automatic;
        var values = state.Split(new[] { ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (values.Length is < 1 or > 12) throw new ArgumentException("Enter one to twelve IPv4 DNS addresses.");
        var canonical = values.Select(value =>
        {
            if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != AddressFamily.InterNetwork ||
                address.Equals(IPAddress.Any) || address.Equals(IPAddress.Broadcast) ||
                address.GetAddressBytes()[0] >= 224)
                throw new ArgumentException("DNS addresses must be usable IPv4 unicast addresses.");
            if (!string.Equals(value, address.ToString(), StringComparison.Ordinal))
                throw new ArgumentException("Use canonical dotted-decimal IPv4 addresses.");
            return address.ToString();
        }).ToArray();
        if (canonical.Distinct(StringComparer.Ordinal).Count() != canonical.Length)
            throw new ArgumentException("Duplicate DNS server addresses.");
        return string.Join(",", canonical);
    }

    public static NetworkInterface Resolve(Guid id)
    {
        var matches = NetworkInterface.GetAllNetworkInterfaces()
            .Where(a => Guid.TryParse(a.Id, out Guid adapter) && adapter == id).ToArray();
        if (matches.Length != 1 || !matches[0].Supports(NetworkInterfaceComponent.IPv4) ||
            matches[0].NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            throw new InvalidOperationException("The selected IPv4 adapter is unavailable or unsupported.");
        return matches[0];
    }

    public static string Read(Guid id)
    {
        _ = Resolve(id);
        var settings = new Settings { Version = 1 };
        uint result = GetInterfaceDnsSettings(id, ref settings);
        if (result != 0) Check(result);
        try
        {
            if (!string.IsNullOrEmpty(Marshal.PtrToStringUni(settings.ProfileNameServer)))
                throw new InvalidOperationException("Profile-managed DNS settings are not supported.");
            string? names = Marshal.PtrToStringUni(settings.NameServer);
            return string.IsNullOrWhiteSpace(names) ? Automatic : Normalize(names);
        }
        finally { FreeInterfaceDnsSettings(ref settings); }
    }

    public static void Change(Guid id, string expected, string desired)
    {
        expected = Normalize(expected);
        desired = Normalize(desired);
        if (Read(id) != expected) throw new InvalidOperationException("DNS settings changed since preview.");
        if (expected == desired) return;
        try
        {
            Set(id, desired);
            if (Read(id) != desired) throw new InvalidOperationException("Windows did not verify the requested DNS setting.");
        }
        catch
        {
            // Only restore an original after a recognized transition. Preserve an unrelated external edit.
            var actual = Read(id);
            if (actual == desired)
            {
                Set(id, expected);
                if (Read(id) != expected) throw new InvalidOperationException("DNS rollback verification failed.");
            }
            else if (actual != expected) throw new InvalidOperationException("DNS state changed unexpectedly. Recovery data retained.");
            throw;
        }
    }

    private static void Set(Guid id, string desired)
    {
        _ = Resolve(id);
        IntPtr value = Marshal.StringToHGlobalUni(desired == Automatic ? string.Empty : desired);
        try
        {
            var settings = new Settings { Version = 1, Flags = 2, NameServer = value };
            Check(SetInterfaceDnsSettings(id, ref settings));
        }
        finally { Marshal.FreeHGlobal(value); }
    }
}
