using System.Diagnostics;

namespace KaraokeLightingController;

internal static class BlackoutIdleShutdown
{
    public static bool HasExpired(long blackoutStartedAt, long now, int timeoutMinutes)
    {
        if (blackoutStartedAt <= 0 || now < blackoutStartedAt || timeoutMinutes < 1)
        {
            return false;
        }

        return Stopwatch.GetElapsedTime(blackoutStartedAt, now) >=
            TimeSpan.FromMinutes(timeoutMinutes);
    }
}
