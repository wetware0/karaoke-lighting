using System.Text;

namespace KaraokeLightingController;

public sealed record ShowPathResolution(
    string SourceRoot,
    string RelativeFolder,
    string ShowPath,
    string CuePath);

public static class ShowPathResolver
{
    public static ShowPathResolution? Resolve(
        string sourcePath,
        string artist,
        string title,
        IEnumerable<string> sourceRoots,
        string showRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(artist);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(sourceRoots);
        ArgumentException.ThrowIfNullOrWhiteSpace(showRoot);

        if (!Path.IsPathFullyQualified(sourcePath) || !Path.IsPathFullyQualified(showRoot))
        {
            return null;
        }

        string fullSource = Path.GetFullPath(sourcePath);
        string? matchedRoot = sourceRoots
            .Where(root => !string.IsNullOrWhiteSpace(root) && Path.IsPathFullyQualified(root))
            .Select(Path.GetFullPath)
            .Where(root => IsWithinRoot(fullSource, root))
            .OrderByDescending(root => root.Length)
            .FirstOrDefault();
        if (matchedRoot is null)
        {
            return null;
        }

        string relativeSource = Path.GetRelativePath(matchedRoot, fullSource);
        string relativeFolder = Path.GetDirectoryName(relativeSource) ?? string.Empty;
        string baseName = FriendlyBaseName(artist, title);
        string targetFolder = Path.GetFullPath(Path.Combine(showRoot, relativeFolder));
        string fullShowRoot = Path.GetFullPath(showRoot);
        if (!IsSameOrWithinRoot(targetFolder, fullShowRoot))
        {
            return null;
        }

        return new ShowPathResolution(
            matchedRoot,
            relativeFolder,
            Path.Combine(targetFolder, $"{baseName}.klshow.json"),
            Path.Combine(targetFolder, $"{baseName}.klcues.json"));
    }

    public static string FriendlyBaseName(string artist, string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artist);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        return $"{SafeFilePart(artist)} - {SafeFilePart(title)}";
    }

    private static bool IsWithinRoot(string path, string root)
    {
        string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return path.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrWithinRoot(string path, string root)
    {
        string normalizedPath = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedPath.Equals(normalizedRoot, StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeFilePart(string value)
    {
        HashSet<char> invalid = [.. Path.GetInvalidFileNameChars()];
        string normalized = value.Trim().Normalize(NormalizationForm.FormKC);
        string cleaned = string.Concat(normalized.Select(character =>
        {
            char portable = character switch
            {
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2015' or '\u2212' => '-',
                '\u2018' or '\u2019' or '\u201A' or '\u201B' or '\u02B9' or '\u02BA' or '\u02BC' or '\uFF07' => '\'',
                '\u201C' or '\u201D' or '\u201E' or '\u201F' or '\u2032' or '\u2033' or '\u2035' or '\u2036' => '\'',
                '\u00A0' => ' ',
                _ => character
            };
            return invalid.Contains(portable) ? '_' : portable;
        }));
        cleaned = cleaned.TrimEnd(' ', '.');
        return string.IsNullOrWhiteSpace(cleaned) ? "Unknown" : cleaned;
    }
}
