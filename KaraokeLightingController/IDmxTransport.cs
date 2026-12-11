namespace KaraokeLightingController;

public interface IDmxTransport : IDisposable
{
    string Description { get; }
    long FramesSent { get; }
    string State { get; }

    void Send(ReadOnlySpan<byte> dmxSlots);
}

public static class DmxTransportFactory
{
    public static IDmxTransport Create(LightingConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.Output.Mode switch
        {
            DmxOutputMode.ArtNet => new ArtNetSender(
                configuration.Output.ArtNetHost,
                configuration.Output.ArtNetUniverse),
            DmxOutputMode.Ftdi => new FtdiDmxTransport(
                configuration.Output.FtdiSerialNumber,
                configuration.Safety.StaleStateTimeoutMilliseconds),
            _ => throw new DmxTransportException(
                $"Unsupported DMX output mode: {configuration.Output.Mode}.")
        };
    }
}

public sealed class DmxTransportException : Exception
{
    public DmxTransportException(string message)
        : base(message)
    {
    }

    public DmxTransportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
