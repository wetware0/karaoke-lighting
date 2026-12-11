using System.Text.Json;
using System.Text.Json.Serialization;

namespace KaraokeLightingController;

public enum MediaSourceMode
{
    Music,
    Karaoke
}

public enum DmxOutputMode
{
    Ftdi,
    ArtNet
}

public sealed record MediaSourceRoot(MediaSourceMode Mode, string Path);

public sealed record DmxOutputConfiguration(
    DmxOutputMode Mode,
    string FtdiSerialNumber,
    string ArtNetHost,
    ushort ArtNetUniverse);

public sealed record BackgroundSpotConfiguration(
    int Pan,
    int Tilt,
    int TimeoutSeconds)
{
    public int MovementSpeed { get; init; } = 80;
}

public sealed record LightingSafetyConfiguration(
    int StaleStateTimeoutMilliseconds,
    int PhotoboothTimeoutSeconds)
{
    public int BlackoutShutdownMinutes { get; init; } = 20;
}

public sealed record LightingConfiguration(
    int SchemaVersion,
    MediaSourceRoot[] SourceRoots,
    string ShowRoot,
    DmxOutputConfiguration Output,
    LightingSafetyConfiguration Safety)
{
    public const int CurrentSchemaVersion = 1;

    public BackgroundSpotConfiguration BackgroundSpot { get; init; } = new(40, 255, 600);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string LastKnownGoodPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KaraokeLighting",
        "Controller",
        "lighting-settings.last-known-good.json");

    public static string DefaultPath
    {
        get
        {
            string? overridePath = Environment.GetEnvironmentVariable("KARAOKE_LIGHTING_CONFIG");
            if (!string.IsNullOrWhiteSpace(overridePath))
            {
                return Path.GetFullPath(overridePath);
            }

            string userPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KaraokeLighting",
                "Controller",
                "lighting-settings.json");
            return File.Exists(userPath)
                ? userPath
                : Path.Combine(AppContext.BaseDirectory, "lighting-settings.json");
        }
    }

    public static LightingConfiguration Load()
    {
        return Load(DefaultPath);
    }

    public static LightingConfiguration Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            return CreateDefault();
        }

        LightingConfiguration? configuration;
        try
        {
            string json = File.ReadAllText(path);
            configuration = JsonSerializer.Deserialize<LightingConfiguration>(json, JsonOptions);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new LightingConfigurationException(
                $"Could not read lighting configuration '{path}': {exception.Message}",
                exception);
        }

        if (configuration is null)
        {
            throw new LightingConfigurationException($"Lighting configuration '{path}' is empty.");
        }

        string[] errors = configuration.ValidationErrors().ToArray();
        if (errors.Length > 0)
        {
            throw new LightingConfigurationException(
                $"Lighting configuration '{path}' is invalid:{Environment.NewLine}- " +
                string.Join($"{Environment.NewLine}- ", errors));
        }

        return configuration with
        {
            SourceRoots = configuration.SourceRoots
                .Select(root => root with { Path = Path.GetFullPath(root.Path) })
                .ToArray(),
            ShowRoot = Path.GetFullPath(configuration.ShowRoot)
        };
    }

    public static LightingConfiguration CreateDefault()
    {
        string dataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KaraokeLighting");
        return new LightingConfiguration(
            CurrentSchemaVersion,
            [
                new MediaSourceRoot(MediaSourceMode.Music, Path.Combine(dataRoot, "Music")),
                new MediaSourceRoot(MediaSourceMode.Karaoke, Path.Combine(dataRoot, "Karaoke"))
            ],
            Path.Combine(dataRoot, "Shows"),
            new DmxOutputConfiguration(
                DmxOutputMode.ArtNet,
                "YOUR_FTDI_SERIAL",
                "127.0.0.1",
                0),
            new LightingSafetyConfiguration(2000, 60));
    }

    public static void SaveLastKnownGood(LightingConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        string[] errors = configuration.ValidationErrors().ToArray();
        if (errors.Length > 0)
        {
            throw new LightingConfigurationException(
                "Cannot save an invalid last-known-good lighting configuration.");
        }

        string? folder = Path.GetDirectoryName(LastKnownGoodPath);
        if (folder is null)
        {
            throw new LightingConfigurationException("The last-known-good configuration path is invalid.");
        }

        Directory.CreateDirectory(folder);
        string temporaryPath = LastKnownGoodPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(configuration, JsonOptions));
        File.Move(temporaryPath, LastKnownGoodPath, true);
    }

    public static bool TryLoadLastKnownGood(out LightingConfiguration? configuration)
    {
        try
        {
            configuration = Load(LastKnownGoodPath);
            return File.Exists(LastKnownGoodPath);
        }
        catch (Exception exception) when (
            exception is LightingConfigurationException or ArgumentException)
        {
            configuration = null;
            return false;
        }
    }

    public IEnumerable<string> ValidationErrors()
    {
        if (SchemaVersion != CurrentSchemaVersion)
        {
            yield return $"schemaVersion must be {CurrentSchemaVersion}.";
        }

        if (SourceRoots is null || SourceRoots.Length == 0)
        {
            yield return "sourceRoots must contain at least one music or karaoke folder.";
        }
        else
        {
            HashSet<string> identities = new(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < SourceRoots.Length; index++)
            {
                MediaSourceRoot? root = SourceRoots[index];
                if (root is null)
                {
                    yield return $"sourceRoots[{index}] is missing.";
                    continue;
                }
                if (!Enum.IsDefined(root.Mode))
                {
                    yield return $"sourceRoots[{index}].mode must be music or karaoke.";
                }
                if (string.IsNullOrWhiteSpace(root.Path) || !Path.IsPathFullyQualified(root.Path))
                {
                    yield return $"sourceRoots[{index}].path must be an absolute path.";
                }
                else if (!identities.Add($"{root.Mode}:{Path.GetFullPath(root.Path)}"))
                {
                    yield return $"sourceRoots[{index}] duplicates an earlier source root.";
                }
            }
        }

        if (string.IsNullOrWhiteSpace(ShowRoot) || !Path.IsPathFullyQualified(ShowRoot))
        {
            yield return "showRoot must be an absolute path.";
        }

        if (Output is null)
        {
            yield return "output is required.";
        }
        else
        {
            if (!Enum.IsDefined(Output.Mode))
            {
                yield return "output.mode must be ftdi or artNet.";
            }
            if (string.IsNullOrWhiteSpace(Output.FtdiSerialNumber))
            {
                yield return "output.ftdiSerialNumber is required.";
            }
            if (string.IsNullOrWhiteSpace(Output.ArtNetHost))
            {
                yield return "output.artNetHost is required.";
            }
            if (Output.ArtNetUniverse > 32767)
            {
                yield return "output.artNetUniverse must be between 0 and 32767.";
            }
        }

        if (Safety is null)
        {
            yield return "safety is required.";
        }
        else
        {
            if (Safety.StaleStateTimeoutMilliseconds is < 250 or > 60000)
            {
                yield return "safety.staleStateTimeoutMilliseconds must be between 250 and 60000.";
            }
            if (Safety.PhotoboothTimeoutSeconds is < 1 or > 3600)
            {
                yield return "safety.photoboothTimeoutSeconds must be between 1 and 3600.";
            }
            if (Safety.BlackoutShutdownMinutes is < 1 or > 1440)
            {
                yield return "safety.blackoutShutdownMinutes must be between 1 and 1440.";
            }
        }

        if (BackgroundSpot is null)
        {
            yield return "backgroundSpot is required.";
        }
        else
        {
            if (BackgroundSpot.Pan is < 0 or > 255)
            {
                yield return "backgroundSpot.pan must be between 0 and 255.";
            }
            if (BackgroundSpot.Tilt is < 0 or > 255)
            {
                yield return "backgroundSpot.tilt must be between 0 and 255.";
            }
            if (BackgroundSpot.TimeoutSeconds is < 1 or > 3600)
            {
                yield return "backgroundSpot.timeoutSeconds must be between 1 and 3600.";
            }
            if (BackgroundSpot.MovementSpeed is < 0 or > 255)
            {
                yield return "backgroundSpot.movementSpeed must be between 0 and 255.";
            }
        }
    }
}

public sealed class LightingConfigurationException : Exception
{
    public LightingConfigurationException(string message)
        : base(message)
    {
    }

    public LightingConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
