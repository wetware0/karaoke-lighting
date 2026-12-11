using System.Text.Json;

namespace KaraokeLightingController;

internal static class ControllerLog
{
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions StatusJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KaraokeLighting",
        "Controller");

    public static string StatusPath => Path.Combine(Folder, "status.json");

    public static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, $"controller-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(path, $"{DateTimeOffset.Now:O}  {message}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }

    public static void WriteStatus(ControllerRuntimeStatus status)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Folder);
                string temporaryPath = StatusPath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(status, StatusJson));
                File.Move(temporaryPath, StatusPath, true);
            }
        }
        catch
        {
        }
    }
}

internal sealed record ControllerRuntimeStatus(
    DateTimeOffset UpdatedAt,
    string Command,
    string Artist,
    string Title,
    string Source,
    string Show,
    string Section,
    string Output,
    string OutputState,
    long FramesSent,
    string LiveAudio,
    string State,
    string PlaybackState,
    long PlaybackPositionMilliseconds,
    long PlaybackDurationMilliseconds);
