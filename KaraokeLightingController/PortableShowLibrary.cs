namespace KaraokeLightingController;

internal static class PortableShowLibrary
{
    private const long DurationToleranceMilliseconds = 1500;
    private const string KaraokeOverrideFolder = "Karaoke";

    public static ShowPathResolution? Resolve(
        LightingOptions options,
        LightingConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(options.FilePath))
        {
            return null;
        }

        return ShowPathResolver.Resolve(
            options.FilePath,
            options.Artist,
            options.Title,
            configuration.SourceRoots.Select(root => root.Path),
            configuration.ShowRoot);
    }

    public static async Task<PreparedShowLoadResult> LoadForTrackAsync(
        LightingOptions options,
        LightingConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ShowPathResolution? resolution = Resolve(options, configuration);
        if (resolution is null &&
            DigitalCenterSharedTrack.TryParse(options.CoverUrl, options.Command, out _))
        {
            return await LoadSharedTrackAsync(options, configuration, cancellationToken);
        }

        if (resolution is null)
        {
            return new PreparedShowLoadResult(null, null, "source does not match a configured root");
        }

        List<(ShowPathResolution Resolution, string Reason)> candidates = [];
        if (options.Command == LightingCommand.Karaoke)
        {
            candidates.Add((KaraokeOverride(resolution, configuration.ShowRoot), "prepared karaoke override"));
        }
        candidates.Add((resolution, "prepared show"));

        PreparedShowLoadResult? rejected = null;
        long? sourceDuration = File.Exists(options.FilePath)
            ? ReadDurationMilliseconds(options.FilePath)
            : null;
        foreach ((ShowPathResolution candidate, string reason) in candidates)
        {
            PreparedLightShow? show = await ShowLibrary.LoadAsync(candidate.ShowPath, cancellationToken);
            if (show is null)
            {
                continue;
            }

            if (sourceDuration is not null &&
                !DurationsMatch(sourceDuration.Value, show.Track.DurationMs))
            {
                rejected = new PreparedShowLoadResult(
                    null,
                    candidate,
                    $"duration mismatch, media {sourceDuration.Value} ms and show {show.Track.DurationMs} ms");
                continue;
            }

            return new PreparedShowLoadResult(show, candidate, reason);
        }

        return rejected ?? new PreparedShowLoadResult(null, resolution, "prepared show not found");
    }

    private static async Task<PreparedShowLoadResult> LoadSharedTrackAsync(
        LightingOptions options,
        LightingConfiguration configuration,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(configuration.ShowRoot))
        {
            return new PreparedShowLoadResult(null, null, "shared track show root not found");
        }

        string fileName = $"{ShowPathResolver.FriendlyBaseName(options.Artist, options.Title)}.klshow.json";
        string karaokeRoot = Path.Combine(configuration.ShowRoot, KaraokeOverrideFolder);
        if (options.Command == LightingCommand.Karaoke && Directory.Exists(karaokeRoot))
        {
            PreparedShowLoadResult? overrideResult = await LoadUniqueSharedShowAsync(
                options,
                karaokeRoot,
                fileName,
                "prepared shared karaoke override",
                cancellationToken);
            if (overrideResult is not null)
            {
                return overrideResult;
            }
        }

        return await LoadUniqueSharedShowAsync(
            options,
            configuration.ShowRoot,
            fileName,
            "prepared shared show",
            cancellationToken,
            karaokeRoot) ?? new PreparedShowLoadResult(null, null, "prepared shared show not found");
    }

    private static async Task<PreparedShowLoadResult?> LoadUniqueSharedShowAsync(
        LightingOptions options,
        string searchRoot,
        string fileName,
        string successReason,
        CancellationToken cancellationToken,
        string? excludedRoot = null)
    {
        string[] matches;
        try
        {
            matches = Directory
                .EnumerateFiles(searchRoot, "*.klshow.json", SearchOption.AllDirectories)
                .Where(path =>
                    Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase) &&
                    (excludedRoot is null || !IsSameOrWithinRoot(path, excludedRoot)))
                .Take(2)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ControllerLog.Write($"Could not search the shared show library: {exception.Message}");
            return new PreparedShowLoadResult(null, null, "shared show search failed");
        }

        if (matches.Length == 0)
        {
            return null;
        }
        if (matches.Length > 1)
        {
            return new PreparedShowLoadResult(null, null, "multiple prepared shows match shared artist and title");
        }

        string showPath = matches[0];
        PreparedLightShow? show = await ShowLibrary.LoadAsync(showPath, cancellationToken);
        if (show is null ||
            !show.Track.Artist.Equals(options.Artist, StringComparison.OrdinalIgnoreCase) ||
            !show.Track.Title.Equals(options.Title, StringComparison.OrdinalIgnoreCase))
        {
            return new PreparedShowLoadResult(null, null, "shared show metadata does not match");
        }

        string relativePath = Path.GetRelativePath(searchRoot, showPath);
        string relativeFolder = Path.GetDirectoryName(relativePath) ?? string.Empty;
        ShowPathResolution sharedResolution = new(
            string.Empty,
            relativeFolder,
            showPath,
            ShowLibrary.CuePathForShow(showPath));
        return new PreparedShowLoadResult(show, sharedResolution, successReason);
    }

    private static ShowPathResolution KaraokeOverride(
        ShowPathResolution resolution,
        string showRoot)
    {
        string overrideRoot = Path.Combine(showRoot, KaraokeOverrideFolder);
        string targetFolder = Path.Combine(overrideRoot, resolution.RelativeFolder);
        string fileName = Path.GetFileName(resolution.ShowPath);
        string showPath = Path.Combine(targetFolder, fileName);
        return resolution with
        {
            ShowPath = showPath,
            CuePath = ShowLibrary.CuePathForShow(showPath)
        };
    }

    private static bool IsSameOrWithinRoot(string path, string root)
    {
        string normalizedPath = Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string normalizedRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool DurationsMatch(long mediaDurationMs, long showDurationMs)
    {
        return Math.Abs(mediaDurationMs - showDurationMs) <= DurationToleranceMilliseconds;
    }

    private static long? ReadDurationMilliseconds(string filePath)
    {
        try
        {
            using TagLib.File media = TagLib.File.Create(filePath);
            return (long)Math.Round(media.Properties.Duration.TotalMilliseconds);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or TagLib.CorruptFileException)
        {
            ControllerLog.Write($"Could not read media duration for '{filePath}': {exception.Message}");
            return null;
        }
    }
}

internal sealed record PreparedShowLoadResult(
    PreparedLightShow? Show,
    ShowPathResolution? Resolution,
    string Reason);
