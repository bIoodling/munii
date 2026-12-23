using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Munii;

internal sealed record PingMeasurement(string Status, long? Milliseconds);
internal sealed record PingRun(string Address, IReadOnlyList<PingMeasurement> Samples)
{
    public int Received => Samples.Count(s => s.Milliseconds.HasValue);
    public double LossPercent => Samples.Count == 0 ? 0 : 100.0 * (Samples.Count - Received) / Samples.Count;
    public double? Mean => Received == 0 ? null : Samples.Where(s => s.Milliseconds.HasValue).Average(s => s.Milliseconds!.Value);
    public long? Maximum => Received == 0 ? null : Samples.Max(s => s.Milliseconds);
    public double? Jitter
    {
        get
        {
            var intervals = new List<double>();
            for (int i = 1; i < Samples.Count; i++)
                if (Samples[i - 1].Milliseconds is long a && Samples[i].Milliseconds is long b)
                    intervals.Add(Math.Abs((double)b - a));
            return intervals.Count == 0 ? null : intervals.Average();
        }
    }
}

internal sealed record MtuResult(int? LargestSuccessfulIpPacket, int? SmallestTooBigIpPacket, string Conclusion);

internal static class NetworkDiagnostics
{
    public static async Task<IPAddress> Resolve(string target, CancellationToken token)
    {
        target = target.Trim();
        if (IPAddress.TryParse(target, out var address)) return address;
        if (target.Length > 253 || Uri.CheckHostName(target) != UriHostNameType.Dns)
            throw new ArgumentException("Enter a host name or IP address.");
        var addresses = await Dns.GetHostAddressesAsync(target, token).ConfigureAwait(false);
        return addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault()
            ?? throw new InvalidOperationException("No network address resolved");
    }

    public static async Task<PingRun> PingTest(IPAddress address, int count, CancellationToken token)
    {
        if (count < 2 || count > 60) throw new ArgumentOutOfRangeException(nameof(count));
        using var ping = new Ping();
        var samples = new List<PingMeasurement>();
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var wait = TimeSpan.FromMilliseconds(i * 500) - timer.Elapsed;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, token).ConfigureAwait(false);
            try
            {
                var reply = await ping.SendPingAsync(address, TimeSpan.FromSeconds(1.5), new byte[32], null, token).ConfigureAwait(false);
                samples.Add(new(reply.Status.ToString(), reply.Status == IPStatus.Success ? reply.RoundtripTime : null));
            }
            catch (PingException) { samples.Add(new("ICMP request failed", null)); }
        }
        return new(address.ToString(), samples);
    }

    public static async Task<MtuResult> ProbeMtu(IPAddress address, int cap, CancellationToken token)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork || cap < 576 || cap > 9000)
            throw new ArgumentException("MTU probing requires an IPv4 target and a maximum packet size of 576–9000 bytes.");
        using var ping = new Ping();
        async Task<IPStatus> Probe(int size)
        {
            var reply = await ping.SendPingAsync(address, TimeSpan.FromSeconds(1.5), new byte[size - 28],
                new PingOptions(128, true), token).ConfigureAwait(false);
            return reply.Status;
        }

        if (await Probe(576) != IPStatus.Success)
            return new(null, null, "Small packet did not succeed; ICMP filtering or packet loss makes the path MTU inconclusive.");
        if (cap == 576) return new(576, null, "Maximum tested size succeeded.");
        var largest = 576;
        var highStatus = await Probe(cap);
        if (highStatus == IPStatus.Success) return new(cap, null, "Maximum tested size succeeded; path MTU may be higher.");
        if (highStatus != IPStatus.PacketTooBig)
            return new(largest, null, $"Large probe returned {highStatus}; no reliable fragmentation boundary.");
        int smallestTooBig = cap;
        while (smallestTooBig - largest > 1)
        {
            int middle = largest + (smallestTooBig - largest) / 2;
            var result = await Probe(middle);
            if (result == IPStatus.Success) largest = middle;
            else if (result == IPStatus.PacketTooBig) smallestTooBig = middle;
            else return new(largest, smallestTooBig, $"Probe returned {result}; boundary remains inconclusive.");
        }
        return new(largest, smallestTooBig, "Observed IPv4 DF packet boundary (including 28-byte IPv4/ICMP headers).");
    }
}
