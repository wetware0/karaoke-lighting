using System.Diagnostics;

namespace KaraokeLightingController;

internal enum PreparedPlaybackTransition
{
    None,
    Paused,
    Resumed
}

internal sealed class PreparedShowPlayback
{
    internal const int StartupGraceMilliseconds = 2000;
    internal const int PauseConfirmationMilliseconds = 900;
    internal const int ResumeConfirmationMilliseconds = 120;
    internal const float LiveSilenceLevel = 0.012F;
    internal const float LiveResumeLevel = 0.04F;
    internal const float ExpectedSignalEnergy = 0.08F;

    private const int ExpectedSignalWindowMilliseconds = 300;

    private readonly PreparedLightShow show;
    private readonly LightingCommand command;
    private readonly object sync = new();
    private long startedAt;

    private long pausedAt;
    private long accumulatedPausedTicks;
    private long silenceCandidateAt;
    private long resumeCandidateAt;
    private bool heardLiveAudio;
    private bool explicitlyPaused;

    public PreparedShowPlayback(
        PreparedLightShow show,
        long startedAt,
        LightingCommand command)
    {
        this.show = show ?? throw new ArgumentNullException(nameof(show));
        this.startedAt = startedAt;
        this.command = command;
    }

    public bool IsPaused
    {
        get
        {
            lock (sync)
            {
                return pausedAt != 0;
            }
        }
    }

    public void PauseAt(long positionMilliseconds, long now)
    {
        lock (sync)
        {
            startedAt = StartTimestampFor(positionMilliseconds, now);
            accumulatedPausedTicks = 0;
            pausedAt = now;
            explicitlyPaused = true;
            silenceCandidateAt = 0;
            resumeCandidateAt = 0;
        }
    }

    public void ResumeAt(long positionMilliseconds, long now)
    {
        lock (sync)
        {
            startedAt = StartTimestampFor(positionMilliseconds, now);
            accumulatedPausedTicks = 0;
            pausedAt = 0;
            explicitlyPaused = false;
            silenceCandidateAt = 0;
            resumeCandidateAt = 0;
        }
    }

    public SideWashScene Current(long now)
    {
        lock (sync)
        {
            return PreparedShowPlayer.At(show, ElapsedMilliseconds(now), command);
        }
    }

    public long EffectiveNow(long now)
    {
        lock (sync)
        {
            long clockNow = pausedAt != 0 ? pausedAt : now;
            return clockNow - accumulatedPausedTicks;
        }
    }

    public long ElapsedMilliseconds(long now)
    {
        lock (sync)
        {
            long elapsedTicks = Math.Max(0, EffectiveNow(now) - startedAt);
            return (long)(elapsedTicks * 1000D / Stopwatch.Frequency);
        }
    }

    public PreparedPlaybackTransition Observe(LiveAudioSnapshot audio, long now)
    {
        lock (sync)
        {
            if (explicitlyPaused)
            {
                silenceCandidateAt = 0;
                resumeCandidateAt = 0;
                return PreparedPlaybackTransition.None;
            }

            bool freshAudio = audio.IsFresh(now);

            if (freshAudio && audio.Level >= LiveResumeLevel)
            {
                heardLiveAudio = true;
                silenceCandidateAt = 0;
                if (pausedAt == 0)
                {
                    resumeCandidateAt = 0;
                    return PreparedPlaybackTransition.None;
                }

                resumeCandidateAt = resumeCandidateAt == 0 ? now : resumeCandidateAt;
                if (ElapsedRealMilliseconds(resumeCandidateAt, now) < ResumeConfirmationMilliseconds)
                {
                    return PreparedPlaybackTransition.None;
                }

                accumulatedPausedTicks += Math.Max(0, now - pausedAt);
                pausedAt = 0;
                resumeCandidateAt = 0;
                return PreparedPlaybackTransition.Resumed;
            }

            resumeCandidateAt = 0;
            if (pausedAt != 0 || freshAudio && audio.Level > LiveSilenceLevel)
            {
                silenceCandidateAt = 0;
                return PreparedPlaybackTransition.None;
            }

            long elapsedMs = ElapsedMilliseconds(now);
            bool pastStartupGrace = elapsedMs >= StartupGraceMilliseconds;
            if ((!heardLiveAudio && (!freshAudio || !pastStartupGrace)) ||
                !ExpectedAudioIsActive(elapsedMs))
            {
                silenceCandidateAt = 0;
                return PreparedPlaybackTransition.None;
            }

            silenceCandidateAt = silenceCandidateAt == 0 ? now : silenceCandidateAt;
            if (ElapsedRealMilliseconds(silenceCandidateAt, now) < PauseConfirmationMilliseconds)
            {
                return PreparedPlaybackTransition.None;
            }

            pausedAt = now;
            silenceCandidateAt = 0;
            return PreparedPlaybackTransition.Paused;
        }
    }

    internal bool ExpectedAudioIsActive(long elapsedMs)
    {
        if (show.Analysis.SampleIntervalMs <= 0 ||
            show.Analysis.Energy.Length == 0 ||
            elapsedMs < 0 ||
            elapsedMs >= show.Track.DurationMs)
        {
            return false;
        }

        int interval = show.Analysis.SampleIntervalMs;
        int radius = Math.Max(1, ExpectedSignalWindowMilliseconds / interval);
        int center = Math.Clamp((int)(elapsedMs / interval), 0, show.Analysis.Energy.Length - 1);
        int first = Math.Max(0, center - radius);
        int last = Math.Min(show.Analysis.Energy.Length - 1, center + radius);
        for (int index = first; index <= last; index++)
        {
            if (show.Analysis.Energy[index] >= ExpectedSignalEnergy)
            {
                return true;
            }
        }

        return false;
    }

    private static double ElapsedRealMilliseconds(long start, long end)
    {
        return Math.Max(0, end - start) * 1000D / Stopwatch.Frequency;
    }

    private static long StartTimestampFor(long positionMilliseconds, long now)
    {
        long safePosition = Math.Max(0, positionMilliseconds);
        long elapsedTicks = (long)(safePosition * (double)Stopwatch.Frequency / 1000D);
        return now - elapsedTicks;
    }
}
