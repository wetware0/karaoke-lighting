using KaraokeLightingController;

internal sealed record LegacyMigrationReport(int Copied, int Existing, int Unmatched, int Errors);

internal static class LegacyShowMigrator
{
    public static async Task<LegacyMigrationReport> MigrateAsync(
        string legacyFolder,
        LightingConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(legacyFolder))
        {
            Console.Error.WriteLine($"Legacy show folder not found: {legacyFolder}");
            return new LegacyMigrationReport(0, 0, 0, 1);
        }

        int copied = 0;
        int existing = 0;
        int unmatched = 0;
        int errors = 0;
        foreach (string legacyShowPath in Directory.EnumerateFiles(
            legacyFolder,
            "*.klshow.json",
            SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                PreparedLightShow? show = await ShowLibrary.LoadAsync(legacyShowPath, cancellationToken);
                if (show is null)
                {
                    Console.Error.WriteLine($"Skipped unreadable show: {legacyShowPath}");
                    errors++;
                    continue;
                }

                string? sourcePath = await FindSourceAsync(show, configuration, cancellationToken);
                if (sourcePath is null)
                {
                    Console.WriteLine($"No source match for {show.Track.Artist} - {show.Track.Title}");
                    unmatched++;
                    continue;
                }

                ShowPathResolution? resolution = ShowPathResolver.Resolve(
                    sourcePath,
                    show.Track.Artist,
                    show.Track.Title,
                    configuration.SourceRoots.Select(root => root.Path),
                    configuration.ShowRoot);
                if (resolution is null)
                {
                    unmatched++;
                    continue;
                }

                string legacyCuePath = ShowLibrary.CuePathForShow(legacyShowPath);
                if (File.Exists(resolution.ShowPath) ||
                    File.Exists(legacyCuePath) && File.Exists(resolution.CuePath))
                {
                    Console.WriteLine($"Target already exists, left unchanged: {resolution.ShowPath}");
                    existing++;
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(resolution.ShowPath)!);
                File.Copy(legacyShowPath, resolution.ShowPath, false);
                if (File.Exists(legacyCuePath))
                {
                    File.Copy(legacyCuePath, resolution.CuePath, false);
                }
                Console.WriteLine($"Copied {show.Track.Artist} - {show.Track.Title} to {resolution.ShowPath}");
                copied++;
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
            {
                Console.Error.WriteLine($"Could not migrate {legacyShowPath}: {exception.Message}");
                errors++;
            }
        }

        return new LegacyMigrationReport(copied, existing, unmatched, errors);
    }

    private static async Task<string?> FindSourceAsync(
        PreparedLightShow show,
        LightingConfiguration configuration,
        CancellationToken cancellationToken)
    {
        foreach (MediaSourceRoot root in configuration.SourceRoots)
        {
            if (!Directory.Exists(root.Path))
            {
                continue;
            }

            IEnumerable<string> candidates;
            try
            {
                candidates = Directory.EnumerateFiles(
                    root.Path,
                    show.Track.AudioFile,
                    SearchOption.AllDirectories);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (string candidate in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string hash = await ShowLibrary.ComputeAudioHashAsync(candidate, cancellationToken);
                if (hash.Equals(show.Track.AudioSha256, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }
        return null;
    }
}
