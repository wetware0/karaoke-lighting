using KaraokeLightingController;

if (args.Length > 0 && args[0].Equals("migrate", StringComparison.OrdinalIgnoreCase))
{
    if (args.Length != 2)
    {
        Console.Error.WriteLine("Usage: KaraokeLightingShowBuilder.exe migrate \"legacy show folder\"");
        return 2;
    }

    LightingConfiguration migrationConfiguration;
    try
    {
        migrationConfiguration = LightingConfiguration.Load();
    }
    catch (LightingConfigurationException exception)
    {
        Console.Error.WriteLine(exception.Message);
        return 2;
    }
    LegacyMigrationReport report = await LegacyShowMigrator.MigrateAsync(
        Path.GetFullPath(args[1]),
        migrationConfiguration);
    Console.WriteLine(
        $"Migration complete. Copied {report.Copied}, existing {report.Existing}, " +
        $"unmatched {report.Unmatched}, errors {report.Errors}.");
    return report.Errors == 0 ? 0 : 1;
}

if (args.Length < 4)
{
    Console.Error.WriteLine(
        "Usage: KaraokeLightingShowBuilder.exe karaoke|music \"artist\" \"title\" \"audio file\" [--output \"show root\"]");
    return 2;
}

string mode = args[0].ToLowerInvariant() switch
{
    "karaoke" => "karaoke",
    "music" => "music",
    _ => string.Empty
};
if (mode.Length == 0)
{
    Console.Error.WriteLine("Mode must be karaoke or music.");
    return 2;
}

string artist = args[1];
string title = args[2];
string audioFile = Path.GetFullPath(args[3]);
if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title) || !File.Exists(audioFile))
{
    Console.Error.WriteLine("Artist, title, and an existing audio file are required.");
    return 2;
}

LightingConfiguration configuration;
try
{
    configuration = LightingConfiguration.Load();
}
catch (LightingConfigurationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

string outputFolder = configuration.ShowRoot;
for (int index = 4; index < args.Length; index++)
{
    if (!args[index].Equals("--output", StringComparison.OrdinalIgnoreCase) || ++index >= args.Length)
    {
        Console.Error.WriteLine($"Unknown or incomplete option: {args[index]}");
        return 2;
    }
    outputFolder = Path.GetFullPath(args[index]);
}

Console.WriteLine($"Analysing {artist} - {title}");
Task<PreparedAudioAnalysis> analysisTask = AudioAnalyzer.AnalyzeAsync(audioFile);
Task<string> hashTask = ShowLibrary.ComputeAudioHashAsync(audioFile);

string paletteSource = "track fallback";
double coverConfidence = 0;
RgbColor? coverPrimary = null;
try
{
    TrackArtwork? artwork = TrackArtworkReader.ReadEmbedded(audioFile);
    if (artwork is not null)
    {
        using MemoryStream stream = new(artwork.Data);
        using Image decoded = Image.FromStream(stream);
        using Bitmap bitmap = new(decoded);
        CoverPaletteAnalysis coverAnalysis = CoverPalette.Analyze(bitmap);
        coverConfidence = coverAnalysis.Confidence;
        if (coverAnalysis.Primary is not null)
        {
            coverPrimary = coverAnalysis.Primary.Value;
            paletteSource = "embedded cover";
        }
    }
}
catch
{
    paletteSource = "track fallback";
}

try
{
    await Task.WhenAll(analysisTask, hashTask);
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

PreparedAudioAnalysis analysis = await analysisTask;
string audioHash = await hashTask;
long durationMs = (long)analysis.Energy.Length * analysis.SampleIntervalMs;
TrackPalette palette = PaletteBuilder.ForTrack(artist, title, coverPrimary, coverConfidence);
PreparedLightShow show = new(
    SchemaVersion: 1,
    GeneratorVersion: "0.2.0",
    PerformanceMode: mode,
    Track: new PreparedTrack(
        artist,
        title,
        Path.GetFileName(audioFile),
        audioHash,
        durationMs),
    Palette: [palette.Primary, palette.Secondary],
    Analysis: analysis)
{
    SourceFingerprints = [new PreparedSourceFingerprint(audioHash, durationMs, Path.GetFileName(audioFile))]
};

ShowPathResolution? resolution = ShowPathResolver.Resolve(
    audioFile,
    artist,
    title,
    configuration.SourceRoots.Select(root => root.Path),
    outputFolder);
if (resolution is null)
{
    Console.Error.WriteLine(
        $"The audio file is outside every configured source root. Update {LightingConfiguration.DefaultPath} first.");
    return 2;
}

PreparedLightShow? existingShow = await ShowLibrary.LoadAsync(resolution.ShowPath);
if (existingShow is not null)
{
    show = show with
    {
        SourceFingerprints = existingShow.SourceFingerprints
            .Append(new PreparedSourceFingerprint(audioHash, durationMs, Path.GetFileName(audioFile)))
            .DistinctBy(fingerprint => fingerprint.AudioSha256, StringComparer.OrdinalIgnoreCase)
            .ToArray()
    };
}

string savedPath = await ShowLibrary.SaveToPathAsync(show, resolution.ShowPath);
Console.WriteLine($"Saved {savedPath}");
Console.WriteLine($"Duration: {TimeSpan.FromMilliseconds(durationMs):m\\:ss}");
Console.WriteLine($"Energy samples: {analysis.Energy.Length:N0} at {analysis.SampleIntervalMs} ms");
Console.WriteLine($"Detected beats: {analysis.BeatsMs.Length:N0}");
Console.WriteLine($"Palette: {palette.Family} family, {paletteSource}, cover confidence {coverConfidence:P0}");
return 0;
