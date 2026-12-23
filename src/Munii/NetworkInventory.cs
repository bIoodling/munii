using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Munii;

internal sealed record NetworkLink(string Id, string Name, string Description, string Type, string State,
    long Speed, int? Ipv4Mtu, int? Ipv6Mtu, IReadOnlyList<IPAddress> Dns, IReadOnlyList<IPAddress> Gateways)
{
    public override string ToString() => $"{Name} · {State}";
}

internal sealed record NetworkRate(double ReceiveMbps, double SendMbps);
internal sealed record WifiQuality(uint SignalPercent, uint ReceiveKbps, uint TransmitKbps);

internal static class NetworkInventory
{
    public static IReadOnlyList<NetworkLink> Read()
    {
        var output = new List<NetworkLink>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            try
            {
                var properties = adapter.GetIPProperties();
                int? v4 = null, v6 = null;
                try { if (adapter.Supports(NetworkInterfaceComponent.IPv4)) v4 = properties.GetIPv4Properties()?.Mtu; }
                catch (NetworkInformationException) { }
                try { if (adapter.Supports(NetworkInterfaceComponent.IPv6)) v6 = properties.GetIPv6Properties()?.Mtu; }
                catch (NetworkInformationException) { }
                output.Add(new(adapter.Id, adapter.Name, adapter.Description, adapter.NetworkInterfaceType.ToString(),
                    adapter.OperationalStatus.ToString(), adapter.Speed, v4, v6, properties.DnsAddresses.ToArray(),
                    properties.GatewayAddresses.Select(g => g.Address).Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)).ToArray()));
            }
            catch (NetworkInformationException) { }
        }
        return output.OrderByDescending(a => a.State == "Up").ThenBy(a => a.Name).ToArray();
    }

    private static (long Rx, long Tx, long Stamp) Bytes(string id)
    {
        var adapter = NetworkInterface.GetAllNetworkInterfaces().SingleOrDefault(a => a.Id == id)
            ?? throw new InvalidOperationException("Adapter is no longer available");
        var stats = adapter.GetIPStatistics();
        return (stats.BytesReceived, stats.BytesSent, Stopwatch.GetTimestamp());
    }

    public static async Task<NetworkRate?> SampleRate(string id)
    {
        var start = Bytes(id);
        await Task.Delay(1000).ConfigureAwait(false);
        var end = Bytes(id);
        double seconds = (end.Stamp - start.Stamp) / (double)Stopwatch.Frequency;
        if (seconds <= 0 || end.Rx < start.Rx || end.Tx < start.Tx) return null;
        return new((end.Rx - start.Rx) * 8.0 / seconds / 1000000, (end.Tx - start.Tx) * 8.0 / seconds / 1000000);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Ssid
    {
        public uint Length;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Association
    {
        public Ssid Ssid;
        public uint BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] Bssid;
        public uint PhyType, PhyIndex, SignalQuality, RxRate, TxRate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Connection
    {
        public uint State, Mode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
        public Association Attributes;
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(IntPtr handle, ref Guid interfaceId, int opcode, IntPtr reserved,
        out uint size, out IntPtr data, out int valueType);
    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr memory);
    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

    public static WifiQuality? Wifi(NetworkLink link)
    {
        if (link.Type != "Wireless80211" || !Guid.TryParse(link.Id, out Guid id)) return null;
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0) return null;
        try
        {
            if (WlanQueryInterface(handle, ref id, 7, IntPtr.Zero, out uint size, out var data, out _) != 0) return null;
            try
            {
                if (size < Marshal.SizeOf<Connection>()) return null;
                var connection = Marshal.PtrToStructure<Connection>(data);
                if (connection.State != 1 || connection.Attributes.SignalQuality > 100) return null;
                return new(connection.Attributes.SignalQuality, connection.Attributes.RxRate, connection.Attributes.TxRate);
            }
            finally { WlanFreeMemory(data); }
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }
    }
}
