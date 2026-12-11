using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace KaraokeLightingController;

public static class ArtNetNetwork
{
    public static string DefaultLocalHost()
    {
        IPAddress? address = NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up)
            .Where(network => network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Where(network => !LooksVirtual(network))
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .Select(addressInfo => addressInfo.Address)
            .Where(IsUsableIpv4Address)
            .OrderBy(AddressPriority)
            .FirstOrDefault();

        return (address ?? IPAddress.Loopback).ToString();
    }

    internal static int AddressPriority(IPAddress address)
    {
        byte[] bytes = address.GetAddressBytes();
        if (bytes[0] == 10)
        {
            return 0;
        }
        if (bytes[0] == 192 && bytes[1] == 168)
        {
            return 1;
        }
        if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
        {
            return 2;
        }
        return 3;
    }

    private static bool IsUsableIpv4Address(IPAddress address)
    {
        return address.AddressFamily == AddressFamily.InterNetwork &&
            !IPAddress.IsLoopback(address) &&
            !address.ToString().StartsWith("169.254.", StringComparison.Ordinal);
    }

    private static bool LooksVirtual(NetworkInterface network)
    {
        string identity = $"{network.Name} {network.Description}";
        string[] virtualMarkers = ["virtual", "hyper-v", "wsl", "docker", "vmware", "loopback"];
        return virtualMarkers.Any(marker => identity.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ArtNetSender : IDmxTransport
{
    private readonly UdpClient client;
    private readonly IPEndPoint destination;
    private readonly ushort universe;
    private byte sequence;

    public ArtNetSender(string host, ushort universe)
    {
        IPAddress address = ResolveIpv4Address(host);
        destination = new IPEndPoint(address, 6454);
        this.universe = universe;

        client = new UdpClient(AddressFamily.InterNetwork)
        {
            EnableBroadcast = true
        };
    }

    public long PacketsSent { get; private set; }
    public long FramesSent => PacketsSent;
    public string Description => $"Art-Net {destination.Address}:6454, universe {universe}";
    public string State => "active";

    public void Send(ReadOnlySpan<byte> dmxSlots)
    {
        sequence++;
        if (sequence == 0)
        {
            sequence = 1;
        }

        byte[] packet = ArtNetPacket.Build(universe, dmxSlots, sequence);
        client.Send(packet, packet.Length, destination);
        PacketsSent++;
    }

    public void Dispose() => client.Dispose();

    private static IPAddress ResolveIpv4Address(string host)
    {
        if (IPAddress.TryParse(host, out IPAddress? parsed))
        {
            if (parsed.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new ArgumentException("The Art-Net host must be an IPv4 address.");
            }

            return parsed;
        }

        IPAddress? resolved = Dns.GetHostAddresses(host)
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);

        return resolved ?? throw new ArgumentException($"Could not resolve an IPv4 address for {host}.");
    }
}

public static class ArtNetPacket
{
    private static readonly byte[] Header = Encoding.ASCII.GetBytes("Art-Net\0");

    public static byte[] Build(ushort universe, ReadOnlySpan<byte> dmxSlots, byte sequence)
    {
        if (universe > 32767)
        {
            throw new ArgumentOutOfRangeException(nameof(universe));
        }

        if (dmxSlots.Length is < 2 or > 512)
        {
            throw new ArgumentOutOfRangeException(nameof(dmxSlots), "ArtDMX data must contain between 2 and 512 slots.");
        }

        int dmxLength = dmxSlots.Length;
        if ((dmxLength & 1) != 0)
        {
            dmxLength++;
        }

        byte[] packet = new byte[18 + dmxLength];
        Header.CopyTo(packet, 0);
        packet[8] = 0x00;
        packet[9] = 0x50;
        packet[10] = 0x00;
        packet[11] = 0x0E;
        packet[12] = sequence;
        packet[13] = 0x00;
        packet[14] = (byte)(universe & 0xFF);
        packet[15] = (byte)(universe >> 8);
        packet[16] = (byte)(dmxLength >> 8);
        packet[17] = (byte)(dmxLength & 0xFF);

        dmxSlots.CopyTo(packet.AsSpan(18));
        return packet;
    }
}
