using System.Text;
using System.Text.Json;

namespace DigitalCenterHookProbe;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            string logFolder = Path.Combine(AppContext.BaseDirectory, "hook-probe-logs");
            Directory.CreateDirectory(logFolder);

            DateTimeOffset capturedAt = DateTimeOffset.Now;
            ProbeInvocation invocation = new(
                capturedAt,
                capturedAt.ToUniversalTime(),
                Environment.ProcessId,
                Environment.ProcessPath ?? string.Empty,
                Environment.CurrentDirectory,
                Environment.CommandLine,
                args.Select(ProbeArgument.From).ToArray());

            string json = JsonSerializer.Serialize(invocation, JsonOptions);
            string timestamp = capturedAt.ToString("yyyyMMdd-HHmmss-fff");
            string uniquePath = Path.Combine(
                logFolder,
                $"invocation-{timestamp}-{Environment.ProcessId}.json");
            File.WriteAllText(uniquePath, json, new UTF8Encoding(false));
            File.WriteAllText(
                Path.Combine(logFolder, "latest.json"),
                json,
                new UTF8Encoding(false));
            File.WriteAllText(
                Path.Combine(logFolder, "latest.txt"),
                BuildSummary(invocation),
                new UTF8Encoding(false));
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private static string BuildSummary(ProbeInvocation invocation)
    {
        StringBuilder text = new();
        text.AppendLine($"Captured: {invocation.CapturedAtLocal:yyyy-MM-dd HH:mm:ss.fff zzz}");
        text.AppendLine($"Working folder: {invocation.WorkingDirectory}");
        text.AppendLine($"Raw command line: {invocation.RawCommandLine}");
        text.AppendLine($"Argument count: {invocation.Arguments.Length}");
        for (int index = 0; index < invocation.Arguments.Length; index++)
        {
            ProbeArgument argument = invocation.Arguments[index];
            string kind = argument.IsFile
                ? $"file, {argument.Extension}, {argument.FileLength:N0} bytes"
                : argument.IsDirectory
                    ? "folder"
                    : "text";
            text.AppendLine($"[{index}] {kind}: {argument.Value}");
        }
        return text.ToString();
    }
}

internal sealed record ProbeInvocation(
    DateTimeOffset CapturedAtLocal,
    DateTimeOffset CapturedAtUtc,
    int ProcessId,
    string ExecutablePath,
    string WorkingDirectory,
    string RawCommandLine,
    ProbeArgument[] Arguments);

internal sealed record ProbeArgument(
    string Value,
    bool IsFile,
    bool IsDirectory,
    string Extension,
    long? FileLength)
{
    public static ProbeArgument From(string value)
    {
        bool isFile = File.Exists(value);
        bool isDirectory = Directory.Exists(value);
        long? fileLength = null;
        if (isFile)
        {
            try
            {
                fileLength = new FileInfo(value).Length;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return new ProbeArgument(
            value,
            isFile,
            isDirectory,
            Path.GetExtension(value),
            fileLength);
    }
}
