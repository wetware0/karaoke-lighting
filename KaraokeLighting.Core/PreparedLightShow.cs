using System.Security.Cryptography;
using System.Text.Json;
using System.Drawing;

namespace KaraokeLightingController;

public sealed record PreparedLightShow(
    int SchemaVersion,
    string GeneratorVersion,
    string PerformanceMode,
    PreparedTrack Track,
    RgbColor[] Palette,
    PreparedAudioAnalysis Analysis)
{
    public PreparedLightingSection[] Sections { get; init; } = [];
    public PreparedLightingEvent[] Events { get; init; } = [];
    public PreparedStrobeBurst[] StrobeBursts { get; init; } = [];
    public PreparedSourceFingerprint[] SourceFingerprints { get; init; } = [];
}

public sealed record PreparedSourceFingerprint(
    string AudioSha256,
    long DurationMs,
    string? FileName = null);

public sealed record PreparedLightingSection(
    long StartMs,
    long EndMs,
    string Name,
    RgbColor Primary,
    RgbColor Secondary,
    float Intensity = 1F,
    int SwapIntervalMs = 16000,
    float LiveAccentScale = 1F);

public sealed record PreparedLightingEvent(
    long AtMs,
    string Name,
    RgbColor Color,
    int AttackMs,
    int DecayMs,
    float Strength = 1F);

public sealed record PreparedStrobeBurst(
    long StartMs,
    int DurationMs,
    string Name,
    float RateHz = 2F,
    byte Intensity = 255,
    string Fixture = "background",
    byte StrobeValue = 249);

public sealed record PreparedCueFile(
    int SchemaVersion,
    PreparedLightingSection[] Sections)
{
    public PreparedLightingEvent[] Events { get; init; } = [];
    public PreparedStrobeBurst[] StrobeBursts { get; init; } = [];
}

public sealed record PreparedTrack(
    string Artist,
    string Title,
    string AudioFile,
    string AudioSha256,
    long DurationMs);

public sealed record PreparedAudioAnalysis(
    int SampleIntervalMs,
    float[] Energy,
    long[] BeatsMs,
    long[] DownbeatsMs);

public static class ShowLibrary
{
    public const int CurrentShowSchemaVersion = 1;
    public const int CurrentCueSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static string DefaultFolder => Path.Combine(AppContext.BaseDirectory, "shows");

    public static async Task<string> ComputeAudioHashAsync(
        string audioFile,
        CancellationToken cancellationToken = default)
    {
        await using FileStream stream = new(
            audioFile,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            1024 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string PathForHash(string folder, string audioSha256)
    {
        return Path.Combine(folder, $"{audioSha256}.klshow.json");
    }

    public static string CuePathForHash(string folder, string audioSha256)
    {
        return Path.Combine(folder, $"{audioSha256}.klcues.json");
    }

    public static async Task<string> SaveAsync(
        PreparedLightShow show,
        string? folder = null,
        CancellationToken cancellationToken = default)
    {
        string targetFolder = folder ?? DefaultFolder;
        string targetPath = PathForHash(targetFolder, show.Track.AudioSha256);
        return await SaveToPathAsync(show, targetPath, cancellationToken);
    }

    public static async Task<string> SaveToPathAsync(
        PreparedLightShow show,
        string targetPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(show);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        if (!targetPath.EndsWith(".klshow.json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The target must end with .klshow.json.", nameof(targetPath));
        }

        string? targetFolder = Path.GetDirectoryName(Path.GetFullPath(targetPath));
        if (targetFolder is null)
        {
            throw new ArgumentException("The target must include a folder.", nameof(targetPath));
        }
        Directory.CreateDirectory(targetFolder);
        await using FileStream stream = new(targetPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await JsonSerializer.SerializeAsync(stream, show, JsonOptions, cancellationToken);
        return targetPath;
    }

    public static async Task<PreparedLightShow?> LoadForTrackAsync(
        string audioFile,
        string? folder = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(audioFile))
        {
            return null;
        }

        string hash = await ComputeAudioHashAsync(audioFile, cancellationToken);
        string showPath = PathForHash(folder ?? DefaultFolder, hash);
        return await LoadAsync(showPath, cancellationToken);
    }

    public static async Task<PreparedLightShow?> LoadAsync(
        string showPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(showPath);
        if (!File.Exists(showPath))
        {
            return null;
        }

        await using FileStream stream = new(showPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        PreparedLightShow? show = await JsonSerializer.DeserializeAsync<PreparedLightShow>(
            stream,
            JsonOptions,
            cancellationToken);
        if (show is not { SchemaVersion: CurrentShowSchemaVersion } ||
            show.Track is null ||
            show.Palette is null ||
            show.Analysis is null ||
            show.Analysis.Energy is null ||
            show.Analysis.BeatsMs is null ||
            show.Analysis.DownbeatsMs is null ||
            show.Analysis.SampleIntervalMs <= 0 ||
            show.Track.DurationMs < 0)
        {
            return null;
        }

        PreparedSourceFingerprint[] fingerprints = show.SourceFingerprints ?? [];
        if (fingerprints.Length == 0 && !string.IsNullOrWhiteSpace(show.Track.AudioSha256))
        {
            fingerprints =
            [
                new PreparedSourceFingerprint(
                    show.Track.AudioSha256,
                    show.Track.DurationMs,
                    show.Track.AudioFile)
            ];
        }

        show = show with
        {
            Sections = show.Sections ?? [],
            Events = show.Events ?? [],
            StrobeBursts = show.StrobeBursts ?? [],
            SourceFingerprints = fingerprints
        };

        string cuePath = CuePathForShow(showPath);
        if (!File.Exists(cuePath))
        {
            return show;
        }

        try
        {
            await using FileStream cueStream = new(
                cuePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
            PreparedCueFile? cueFile = await JsonSerializer.DeserializeAsync<PreparedCueFile>(
                cueStream,
                JsonOptions,
                cancellationToken);
            if (cueFile is { SchemaVersion: CurrentCueSchemaVersion })
            {
                show = show with
                {
                    Sections = cueFile.Sections ?? [],
                    Events = cueFile.Events ?? [],
                    StrobeBursts = cueFile.StrobeBursts ?? []
                };
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
        }

        return show;
    }

    public static string CuePathForShow(string showPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(showPath);
        const string suffix = ".klshow.json";
        if (!showPath.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Show files must end with {suffix}.", nameof(showPath));
        }

        return string.Concat(showPath.AsSpan(0, showPath.Length - suffix.Length), ".klcues.json");
    }
}

public static class PaletteBuilder
{
    private static readonly TrackPalette[] Families =
    [
        new("blue", new RgbColor(30, 78, 230), new RgbColor(10, 190, 210)),
        new("red", new RgbColor(230, 28, 42), new RgbColor(245, 108, 18)),
        new("magenta", new RgbColor(220, 28, 158), new RgbColor(45, 68, 230)),
        new("green", new RgbColor(22, 205, 68), new RgbColor(235, 188, 18)),
        new("yellow", new RgbColor(245, 195, 18), new RgbColor(28, 68, 205)),
        new("amber", new RgbColor(245, 112, 18), new RgbColor(138, 42, 210)),
        new("cyan", new RgbColor(8, 190, 205), new RgbColor(205, 32, 145)),
        new("violet", new RgbColor(142, 42, 215), new RgbColor(12, 175, 145))
    ];

    public static TrackPalette ForTrack(
        string artist,
        string title,
        RgbColor? coverPrimary = null,
        double coverConfidence = 0)
    {
        if (coverPrimary is not null && coverConfidence >= 0.40)
        {
            float coverHue = coverPrimary.Value.ToDrawingColor().GetHue();
            return Families.MinBy(family => HueDistance(
                coverHue,
                family.Primary.ToDrawingColor().GetHue()))!;
        }

        byte[] identity = SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{artist.Trim()}\n{title.Trim()}"));
        return Families[identity[7] % Families.Length];
    }

    public static RgbColor Secondary(RgbColor primary)
    {
        Color source = primary.ToDrawingColor();
        float hue = (source.GetHue() + 190F) % 360F;
        float saturation = Math.Clamp(source.GetSaturation(), 0.55F, 0.9F);
        float brightness = Math.Clamp(source.GetBrightness() * 0.85F, 0.35F, 0.52F);
        return FromHsv(hue, saturation, brightness);
    }

    private static float HueDistance(float first, float second)
    {
        float difference = Math.Abs(first - second);
        return Math.Min(difference, 360F - difference);
    }

    private static RgbColor FromHsv(float hue, float saturation, float brightness)
    {
        float chroma = (1F - Math.Abs((2F * brightness) - 1F)) * saturation;
        float segment = hue / 60F;
        float second = chroma * (1F - Math.Abs((segment % 2F) - 1F));
        (float red, float green, float blue) = segment switch
        {
            < 1F => (chroma, second, 0F),
            < 2F => (second, chroma, 0F),
            < 3F => (0F, chroma, second),
            < 4F => (0F, second, chroma),
            < 5F => (second, 0F, chroma),
            _ => (chroma, 0F, second)
        };
        float match = brightness - (chroma / 2F);
        return new RgbColor(
            (byte)Math.Clamp((int)Math.Round((red + match) * 255F), 0, 255),
            (byte)Math.Clamp((int)Math.Round((green + match) * 255F), 0, 255),
            (byte)Math.Clamp((int)Math.Round((blue + match) * 255F), 0, 255));
    }
}

public sealed record TrackPalette(string Family, RgbColor Primary, RgbColor Secondary);
