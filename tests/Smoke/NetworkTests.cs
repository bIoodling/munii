using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Munii;

internal static class NetworkTests
{
    public static void Run()
    {
        var fixture = new PingRun("127.0.0.1", new[] { new PingMeasurement("Success", 10), new PingMeasurement("Success", 15),
            new PingMeasurement("Timeout", null), new PingMeasurement("Success", 20), new PingMeasurement("Success", 30) });
        if (fixture.LossPercent != 20 || fixture.Mean != 18.75 || fixture.Jitter != 7.5)
            throw new Exception("Latency summary math failed");
        using var token = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var loopback = NetworkDiagnostics.PingTest(IPAddress.Loopback, 2, token.Token).GetAwaiter().GetResult();
        if (loopback.Received != 2) throw new Exception("Hosted loopback ping failed");
        var mtu = NetworkDiagnostics.ProbeMtu(IPAddress.Loopback, 576, token.Token).GetAwaiter().GetResult();
        if (mtu.LargestSuccessfulIpPacket != 576) throw new Exception("Hosted loopback DF test failed");
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var endpoint = (IPEndPoint)server.Client.LocalEndPoint!;
        var respond = Task.Run(async () =>
        {
            var query = await server.ReceiveAsync(token.Token);
            byte[] header = query.Buffer.ToArray();
            header[2] = 0x81;
            header[3] = 0x80;
            header[6] = 0;
            header[7] = 1;
            byte[] answer = { 0xc0, 0x0c, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 127, 0, 0, 1 };
            await server.SendAsync(header.Concat(answer).ToArray(), query.RemoteEndPoint, token.Token);
        }, token.Token);
        var result = DnsDiagnostics.Query(endpoint, "example.com", token.Token).GetAwaiter().GetResult();
        respond.GetAwaiter().GetResult();
        if (!result.Milliseconds.HasValue || result.Status != "Reply with answer")
            throw new Exception("Direct local DNS fixture failed: " + result.Status);
        var request = DnsDiagnostics.Build("example.com", 77);
        try { DnsDiagnostics.Parse(request, 78, "example.com"); throw new Exception("Mismatched DNS response accepted"); }
        catch (System.IO.InvalidDataException) { }
        var links = NetworkInventory.Read();
        if (links.Any(l => l.Ipv4Mtu is <= 0 || l.Ipv6Mtu is <= 0)) throw new Exception("Invalid reported MTU");
        Console.WriteLine($"Passed native ICMP, DF probe, local DNS query validation and adapter enumeration ({links.Count} links)");
    }
}
