using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace KaraokeLightingController;

internal sealed class ControllerCommandServer : IDisposable
{
    private const string PipeName = "KaraokeLightingController.Commands";
    private readonly CancellationTokenSource stopping = new();
    private Task? listenTask;
    private int disposed;

    public event Action<string[]>? CommandReceived;

    public void Start()
    {
        listenTask ??= Task.Run(ListenAsync);
    }

    public static bool TrySend(string[] args, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(args);
        string message = JsonSerializer.Serialize(args);
        long deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;

        while (Environment.TickCount64 < deadline)
        {
            try
            {
                using NamedPipeClientStream client = new(
                    ".",
                    PipeName,
                    PipeDirection.Out,
                    PipeOptions.CurrentUserOnly);
                client.Connect(250);
                using StreamWriter writer = new(client, new UTF8Encoding(false)) { AutoFlush = true };
                writer.WriteLine(message);
                return true;
            }
            catch (TimeoutException)
            {
                Thread.Sleep(75);
            }
            catch (IOException)
            {
                Thread.Sleep(75);
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        stopping.Cancel();
        try
        {
            listenTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException exception) when (
            exception.InnerExceptions.All(inner => inner is OperationCanceledException))
        {
        }
        stopping.Dispose();
    }

    private async Task ListenAsync()
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                using NamedPipeServerStream server = new(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stopping.Token);

                using StreamReader reader = new(server, Encoding.UTF8);
                string? message = await reader.ReadLineAsync(stopping.Token);
                if (!string.IsNullOrWhiteSpace(message))
                {
                    string[]? args = JsonSerializer.Deserialize<string[]>(message);
                    if (args is not null)
                    {
                        CommandReceived?.Invoke(args);
                    }
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (IOException)
            {
            }
            catch (JsonException)
            {
            }
        }
    }
}
