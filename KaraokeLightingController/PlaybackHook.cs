using System.Globalization;

namespace KaraokeLightingController;

internal enum PlaybackHookKind
{
    Start,
    Pause,
    Resume,
    Stop
}

internal sealed record PlaybackHook(
    PlaybackHookKind Kind,
    LightingOptions? Track,
    long PositionMilliseconds,
    long DurationMilliseconds)
{
    public static bool TryParse(
        IReadOnlyList<string> args,
        LightingConfiguration configuration,
        out PlaybackHook? hook)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configuration);

        hook = null;
        if (args.Count == 0)
        {
            return false;
        }

        PlaybackHookKind kind;
        if (args[0].Equals("start", StringComparison.OrdinalIgnoreCase))
        {
            kind = PlaybackHookKind.Start;
        }
        else if (args[0].Equals("pause", StringComparison.OrdinalIgnoreCase))
        {
            kind = PlaybackHookKind.Pause;
        }
        else if (args[0].Equals("resume", StringComparison.OrdinalIgnoreCase))
        {
            kind = PlaybackHookKind.Resume;
        }
        else if (args[0].Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            hook = new PlaybackHook(PlaybackHookKind.Stop, null, 0, 0);
            return true;
        }
        else
        {
            return false;
        }

        if (kind == PlaybackHookKind.Pause)
        {
            long pausePosition = ReadMilliseconds(args, 1, "position");
            long pauseDuration = ReadMilliseconds(args, 2, "duration");
            hook = new PlaybackHook(kind, null, pausePosition, pauseDuration);
            return true;
        }

        if (args.Count < 6)
        {
            throw new ArgumentException(
                $"Playback {kind.ToString().ToLowerInvariant()} requires center, artist, title, path, and cover URL values.");
        }

        LightingOptions track = LightingOptions.Parse(
            [args[1], args[2], args[3], args[4], args[5]],
            configuration);
        long position = ReadMilliseconds(args, 6, "position");
        long duration = ReadMilliseconds(args, 7, "duration");
        hook = new PlaybackHook(kind, track, position, duration);
        return true;
    }

    private static long ReadMilliseconds(
        IReadOnlyList<string> args,
        int index,
        string name)
    {
        if (index >= args.Count || string.IsNullOrWhiteSpace(args[index]))
        {
            return 0;
        }

        if (!long.TryParse(
                args[index],
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long value) ||
            value < 0)
        {
            throw new ArgumentException($"Playback {name} must be a non-negative millisecond value.");
        }

        return value;
    }
}
