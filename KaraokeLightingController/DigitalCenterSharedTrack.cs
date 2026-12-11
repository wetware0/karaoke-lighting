namespace KaraokeLightingController;

internal sealed record DigitalCenterSharedTrack(
    Uri CoverUri,
    Uri StreamUri,
    string Plugin,
    string TrackId)
{
    public static bool TryParse(
        string coverUrl,
        LightingCommand command,
        out DigitalCenterSharedTrack sharedTrack)
    {
        sharedTrack = null!;
        if (!Uri.TryCreate(coverUrl, UriKind.Absolute, out Uri? coverUri) ||
            (coverUri.Scheme != Uri.UriSchemeHttp && coverUri.Scheme != Uri.UriSchemeHttps) ||
            !coverUri.AbsolutePath.Equals("/server/cover", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Dictionary<string, string> query = ParseQuery(coverUri.Query);
        if (!query.TryGetValue("token", out string? token) || string.IsNullOrWhiteSpace(token) ||
            !query.TryGetValue("plugin", out string? plugin) || string.IsNullOrWhiteSpace(plugin) ||
            !query.TryGetValue("id", out string? trackId) || string.IsNullOrWhiteSpace(trackId))
        {
            return false;
        }

        bool matchingLibrary = command switch
        {
            LightingCommand.Music => plugin.Equals("musiccenter", StringComparison.OrdinalIgnoreCase),
            LightingCommand.Karaoke => plugin.Equals("karaoke", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (!matchingLibrary)
        {
            return false;
        }

        UriBuilder streamBuilder = new(coverUri)
        {
            Path = "/server/stream"
        };
        sharedTrack = new DigitalCenterSharedTrack(coverUri, streamBuilder.Uri, plugin, trackId);
        return true;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = pair.IndexOf('=');
            string rawName = separator < 0 ? pair : pair[..separator];
            string rawValue = separator < 0 ? string.Empty : pair[(separator + 1)..];
            string name = Uri.UnescapeDataString(rawName.Replace('+', ' '));
            string value = Uri.UnescapeDataString(rawValue.Replace('+', ' '));
            values[name] = value;
        }
        return values;
    }
}
