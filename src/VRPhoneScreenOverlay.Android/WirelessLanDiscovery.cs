using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace VRPhoneScreenOverlay.Android;

// Ask only for Android wireless debugging services. ADB still owns pairing and the transport.
internal static class WirelessLanDiscovery
{
    private static readonly IPAddress _group = IPAddress.Parse("224.0.0.251");
    private const int _port = 5353;
    internal const string RouteHint = "无线连接失败，系统选择的网卡与手机网段不匹配。请检查代理或 VPN 是否绕过局域网，再重试";

    internal readonly record struct Adapter(IPAddress Address, int Prefix)
    {
        public bool Contains(IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork) { return false; }
            uint difference = BinaryPrimitives.ReadUInt32BigEndian(Address.GetAddressBytes()) ^
                BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());
            return (difference >> (32 - Prefix)) == 0;
        }
    }

    private static Adapter[] Adapters()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.SupportsMulticast &&
                    n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or
                        NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.PrefixLength is > 0 and <= 30 &&
                    WirelessAdbEndpoint.TryNormalize($"{a.Address}:1", out _))
                .Select(a => new Adapter(a.Address, a.PrefixLength)).Distinct().ToArray();
        }
        catch (NetworkInformationException) { return []; }
    }

    internal static bool RouteMismatch(string endpoint)
    {
        if (!IPEndPoint.TryParse(endpoint, out var target) || target.AddressFamily != AddressFamily.InterNetwork) { return false; }
        try
        {
            using Socket probe = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // UDP connect asks Windows for a source address without sending a datagram.
            probe.Connect(target);
            return probe.LocalEndPoint is IPEndPoint local && RouteMismatch(Adapters(), target.Address, local.Address);
        }
        catch (SocketException) { return false; }
    }

    internal static bool RouteMismatch(Adapter[] adapters, IPAddress target, IPAddress source) =>
        adapters.Any(a => a.Contains(target)) && !adapters.Any(a => a.Contains(target) && a.Address.Equals(source));

    internal static async ValueTask<string> QueryAsync(string type, CancellationToken token)
    {
        Adapter[] adapters = Adapters();
        if (adapters.Length == 0) { return string.Empty; }
        byte[] query = Query(type);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(950));
        HashSet<string> results = new(StringComparer.Ordinal);
        try
        {
            using Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Bind(new IPEndPoint(IPAddress.Any, _port));
            bool sent = false;
            foreach (Adapter adapter in adapters)
            {
                try
                {
                    socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(_group, adapter.Address));
                    socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, adapter.Address.GetAddressBytes());
                    await socket.SendToAsync(query, SocketFlags.None, new IPEndPoint(_group, _port), timeout.Token).ConfigureAwait(false);
                    sent = true;
                }
                catch (SocketException) { /* An unavailable interface does not prevent discovery on the others. */ }
            }
            if (!sent) { return string.Empty; }
            byte[] buffer = new byte[9000];
            EndPoint any = new IPEndPoint(IPAddress.Any, 0);
            while (results.Count < 64)
            {
                timeout.Token.ThrowIfCancellationRequested();
                var packet = await socket.ReceiveFromAsync(buffer, SocketFlags.None, any, timeout.Token).ConfigureAwait(false);
                if (packet.RemoteEndPoint is IPEndPoint { Port: _port } sender && adapters.Any(a => a.Contains(sender.Address)))
                { ReadServices(buffer.AsSpan(0, packet.ReceivedBytes), type, sender.Address, results); }
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        catch (SocketException) { /* ADB discovery and saved endpoints remain available. */ }
        token.ThrowIfCancellationRequested();
        return string.Join('\n', results);
    }

    private static byte[] Query(string type)
    {
        List<byte> bytes = [0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0];
        foreach (string label in (type + ".local").Split('.'))
        {
            bytes.Add((byte)label.Length);
            bytes.AddRange(Encoding.ASCII.GetBytes(label));
        }
        bytes.AddRange([0, 0, 12, 0, 1]); // PTR, IN
        return bytes.ToArray();
    }

    // Android advertises its own SRV record in the PTR response. Never connect to an unrelated A record.
    internal static void ReadServices(ReadOnlySpan<byte> packet, string type, IPAddress sender, HashSet<string> results)
    {
        if (packet.Length < 12 || (packet[2] & 0x80) == 0) { return; }
        int offset = 12;
        int questions = BinaryPrimitives.ReadUInt16BigEndian(packet[4..]);
        int records = BinaryPrimitives.ReadUInt16BigEndian(packet[6..]) + BinaryPrimitives.ReadUInt16BigEndian(packet[8..]) +
            BinaryPrimitives.ReadUInt16BigEndian(packet[10..]);
        string suffix = "." + type + ".local";
        for (int i = -questions; i < records && results.Count < 64; i++)
        {
            string? name = ReadName(packet, ref offset);
            if (name is null || offset + 4 > packet.Length) { return; }
            if (i < 0) { offset += 4; continue; }
            if (offset + 10 > packet.Length) { return; }
            var record = packet[offset..];
            int length = BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
            offset += 10 + length;
            if (offset > packet.Length) { return; }
            if (length < 7 || BinaryPrimitives.ReadUInt16BigEndian(record) != 33 ||
                BinaryPrimitives.ReadUInt32BigEndian(record[4..]) == 0 || !name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { continue; }
            string instance = name[..^suffix.Length];
            int port = BinaryPrimitives.ReadUInt16BigEndian(record[14..]);
            if (instance.Length > 0 && !instance.Any(char.IsWhiteSpace) && port > 0)
            { results.Add($"{instance}\t{type}\t{sender}:{port}"); }
        }
    }

    private static string? ReadName(ReadOnlySpan<byte> packet, ref int offset)
    {
        StringBuilder name = new();
        int pos = offset;
        bool jumped = false;
        for (int i = 0; i < 128 && pos < packet.Length; i++)
        {
            int size = packet[pos++];
            if (size == 0)
            {
                if (!jumped) { offset = pos; }
                return name.ToString();
            }
            if ((size & 192) == 192 && pos < packet.Length)
            {
                if (!jumped) { offset = pos + 1; jumped = true; }
                int pointer = ((size & 63) << 8) | packet[pos];
                if (pointer >= pos - 1) { return null; }
                pos = pointer;
                continue;
            }
            if (size > 63 || pos + size > packet.Length || name.Length + size > 255) { return null; }
            if (name.Length > 0) { name.Append('.'); }
            name.Append(Encoding.UTF8.GetString(packet.Slice(pos, size)));
            pos += size;
        }
        return null;
    }
}
