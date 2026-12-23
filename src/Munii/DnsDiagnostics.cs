using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Munii;

internal sealed record DnsMeasurement(string Resolver, double? Milliseconds, string Status);
internal sealed record ResolverRun(string Resolver, IReadOnlyList<DnsMeasurement> Samples)
{
    public int Received => Samples.Count(s => s.Milliseconds.HasValue);
    public double? Mean => Received == 0 ? null : Samples.Where(s => s.Milliseconds.HasValue).Average(s => s.Milliseconds!.Value);
}

internal static class DnsDiagnostics
{
    public static string Normalize(string hostname)
    {
        string value = new IdnMapping().GetAscii(hostname.Trim().TrimEnd('.'));
        if (value.Length is 0 or > 253) throw new ArgumentException("Enter a valid DNS host name.");
        foreach (string label in value.Split('.'))
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-' ||
                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
                throw new ArgumentException("Enter a valid DNS host name.");
        return value.ToLowerInvariant();
    }

    internal static byte[] Build(string hostname, ushort id)
    {
        var normalized = Normalize(hostname);
        using var stream = new MemoryStream();
        Span<byte> header = stackalloc byte[12];
        header.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(header, id);
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], 0x0100); // recursion desired
        BinaryPrimitives.WriteUInt16BigEndian(header[4..], 1);
        stream.Write(header);
        foreach (string label in normalized.Split('.'))
        {
            byte[] bytes = Encoding.ASCII.GetBytes(label);
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes);
        }
        stream.WriteByte(0);
        stream.Write(new byte[] { 0, 1, 0, 1 }); // A / IN
        return stream.ToArray();
    }

    private static ushort U16(ReadOnlySpan<byte> data, int offset)
    {
        if (offset < 0 || offset > data.Length - 2) throw new InvalidDataException("Truncated DNS response");
        return BinaryPrimitives.ReadUInt16BigEndian(data[offset..]);
    }

    private static string Name(ReadOnlySpan<byte> packet, ref int offset)
    {
        var labels = new List<string>();
        int cursor = offset, jumps = 0, length = 0;
        bool jumped = false;
        while (true)
        {
            if (cursor < 0 || cursor >= packet.Length) throw new InvalidDataException("Invalid compressed DNS name");
            int count = packet[cursor++];
            if (count == 0)
            {
                if (!jumped) offset = cursor;
                return string.Join(".", labels);
            }
            if ((count & 0xc0) == 0xc0)
            {
                if (cursor >= packet.Length || ++jumps > 32) throw new InvalidDataException("Invalid DNS compression pointer");
                int target = ((count & 0x3f) << 8) | packet[cursor++];
                if (target >= cursor - 2) throw new InvalidDataException("DNS compression pointer does not refer backward");
                if (!jumped) offset = cursor;
                jumped = true;
                cursor = target;
            }
            else
            {
                if (count > 63 || cursor + count > packet.Length || (length += count + 1) > 254)
                    throw new InvalidDataException("Invalid DNS label length");
                labels.Add(Encoding.ASCII.GetString(packet.Slice(cursor, count)));
                cursor += count;
            }
        }
    }

    internal static (bool Truncated, int Code, int Answers) Parse(ReadOnlySpan<byte> bytes, ushort id, string hostname)
    {
        if (bytes.Length < 12 || U16(bytes, 0) != id) throw new InvalidDataException("DNS response transaction does not match");
        ushort flags = U16(bytes, 2);
        if ((flags & 0x8000) == 0 || (flags & 0x7800) != 0 || U16(bytes, 4) != 1)
            throw new InvalidDataException("Unexpected DNS response header");
        int offset = 12;
        if (!Name(bytes, ref offset).Equals(Normalize(hostname), StringComparison.OrdinalIgnoreCase) ||
            U16(bytes, offset) != 1 || U16(bytes, offset + 2) != 1)
            throw new InvalidDataException("DNS response question does not match");
        offset += 4;
        bool truncated = (flags & 0x0200) != 0;
        int answerCount = U16(bytes, 6);
        if (!truncated)
        {
            int records = answerCount + U16(bytes, 8) + U16(bytes, 10);
            for (int i = 0; i < records; i++)
            {
                _ = Name(bytes, ref offset);
                int length = U16(bytes, offset + 8);
                offset += 10 + length;
                if (offset > bytes.Length) throw new InvalidDataException("Truncated DNS resource record");
            }
        }
        return (truncated, flags & 0xf, answerCount);
    }

    public static async Task<DnsMeasurement> Query(IPEndPoint resolver, string hostname, CancellationToken userToken)
    {
        ushort id = (ushort)RandomNumberGenerator.GetInt32(65536);
        byte[] message = Build(hostname, id);
        using var token = CancellationTokenSource.CreateLinkedTokenSource(userToken);
        token.CancelAfter(TimeSpan.FromSeconds(2));
        var timer = Stopwatch.StartNew();
        try
        {
            using var udp = new UdpClient(resolver.AddressFamily);
            udp.Connect(resolver);
            await udp.SendAsync(message, token.Token).ConfigureAwait(false);
            var packet = (await udp.ReceiveAsync(token.Token).ConfigureAwait(false)).Buffer;
            var result = Parse(packet, id, hostname);
            if (result.Truncated)
            {
                using var tcp = new TcpClient(resolver.AddressFamily);
                await tcp.ConnectAsync(resolver.Address, resolver.Port, token.Token).ConfigureAwait(false);
                using var stream = tcp.GetStream();
                var framed = new byte[message.Length + 2];
                BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)message.Length);
                message.CopyTo(framed, 2);
                await stream.WriteAsync(framed, token.Token).ConfigureAwait(false);
                var prefix = new byte[2];
                await stream.ReadExactlyAsync(prefix, token.Token).ConfigureAwait(false);
                var reply = new byte[BinaryPrimitives.ReadUInt16BigEndian(prefix)];
                await stream.ReadExactlyAsync(reply, token.Token).ConfigureAwait(false);
                result = Parse(reply, id, hostname);
                if (result.Truncated) throw new InvalidDataException("DNS TCP response remains truncated");
            }
            if (result.Code != 0 || result.Answers == 0)
                return new(resolver.Address.ToString(), null, $"DNS response code {result.Code}; answers {result.Answers}");
            return new(resolver.Address.ToString(), timer.Elapsed.TotalMilliseconds, "Reply with answer");
        }
        catch (OperationCanceledException) when (!userToken.IsCancellationRequested)
        { return new(resolver.Address.ToString(), null, "Timed out"); }
        catch (Exception e) when (e is IOException or SocketException or InvalidDataException)
        { return new(resolver.Address.ToString(), null, e.Message); }
    }

    public static async Task<IReadOnlyList<ResolverRun>> Benchmark(IReadOnlyList<IPAddress> addresses, string hostname, CancellationToken token)
    {
        if (addresses.Count is < 1 or > 4) throw new ArgumentException("Choose one to four resolvers.");
        var samples = new List<ResolverRun>();
        foreach (var address in addresses.Distinct())
        {
            var records = new List<DnsMeasurement>();
            for (int i = 0; i < 5; i++)
            {
                token.ThrowIfCancellationRequested();
                records.Add(await Query(new IPEndPoint(address, 53), hostname, token).ConfigureAwait(false));
            }
            samples.Add(new(address.ToString(), records));
        }
        return samples;
    }
}
