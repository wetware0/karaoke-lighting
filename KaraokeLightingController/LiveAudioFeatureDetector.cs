using System.Diagnostics;

namespace KaraokeLightingController;

public readonly record struct LiveAudioSnapshot(
    bool IsActive,
    float Level,
    float Bass,
    float Treble,
    float KickStrength,
    float TransientStrength,
    long LastKickAt,
    long LastTransientAt,
    long KickCount,
    long CapturedAt)
{
    public static LiveAudioSnapshot Silent => default;

    public bool IsFresh(long now, double maximumAgeMs = 350)
    {
        return IsActive && CapturedAt > 0 && ElapsedMilliseconds(CapturedAt, now) <= maximumAgeMs;
    }

    public float KickPulse(long now)
    {
        return DecayingPulse(KickStrength, LastKickAt, now, 190);
    }

    public float TransientPulse(long now)
    {
        return DecayingPulse(TransientStrength, LastTransientAt, now, 420);
    }

    private static float DecayingPulse(float strength, long startedAt, long now, double durationMs)
    {
        if (strength <= 0 || startedAt <= 0 || now < startedAt)
        {
            return 0;
        }

        double ageMs = ElapsedMilliseconds(startedAt, now);
        if (ageMs >= durationMs)
        {
            return 0;
        }

        float remaining = 1F - (float)(ageMs / durationMs);
        return strength * remaining * remaining;
    }

    private static double ElapsedMilliseconds(long start, long end)
    {
        return (end - start) * 1000D / Stopwatch.Frequency;
    }
}

public sealed class LiveAudioFeatureDetector
{
    private const float MinimumSignal = 0.0015F;
    private readonly object sync = new();
    private readonly int windowSize;
    private readonly float lowPassAlpha;

    private int samplesInWindow;
    private double totalSquares;
    private double bassSquares;
    private double trebleSquares;
    private float lowPass;
    private float previousLevel;
    private float previousBass;
    private float previousTreble;
    private float averageLevel = 0.006F;
    private float averageBass = 0.003F;
    private float averageTreble = 0.003F;
    private int completedWindows;
    private long lastKickAt;
    private long lastTransientAt;
    private long kickCount;
    private LiveAudioSnapshot snapshot;

    public LiveAudioFeatureDetector(int sampleRate)
    {
        if (sampleRate < 8000)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        windowSize = Math.Max(128, sampleRate / 50);
        lowPassAlpha = 1F - MathF.Exp(-2F * MathF.PI * 180F / sampleRate);
    }

    public LiveAudioSnapshot Current
    {
        get
        {
            lock (sync)
            {
                return snapshot;
            }
        }
    }

    public void Feed(ReadOnlySpan<float> monoSamples)
    {
        foreach (float rawSample in monoSamples)
        {
            float sample = Math.Clamp(rawSample, -1F, 1F);
            lowPass += lowPassAlpha * (sample - lowPass);
            float treble = sample - lowPass;
            totalSquares += sample * sample;
            bassSquares += lowPass * lowPass;
            trebleSquares += treble * treble;
            samplesInWindow++;

            if (samplesInWindow >= windowSize)
            {
                CompleteWindow();
            }
        }
    }

    private void CompleteWindow()
    {
        float level = (float)Math.Sqrt(totalSquares / samplesInWindow);
        float bass = (float)Math.Sqrt(bassSquares / samplesInWindow);
        float treble = (float)Math.Sqrt(trebleSquares / samplesInWindow);
        long now = Stopwatch.GetTimestamp();

        float kickStrength = 0;
        float transientStrength = 0;
        if (completedWindows >= 8 && level >= MinimumSignal)
        {
            float bassRatio = bass / Math.Max(averageBass, 0.0005F);
            float bassRise = Math.Max(0, bass - previousBass);
            if (bassRatio >= 1.32F && bassRise >= 0.0015F && MillisecondsSince(lastKickAt, now) >= 145)
            {
                kickStrength = Math.Clamp(((bassRatio - 1.18F) / 1.5F) + (bassRise * 7F), 0.18F, 1F);
                lastKickAt = now;
                kickCount++;
            }

            float trebleRatio = treble / Math.Max(averageTreble, 0.0005F);
            float trebleRise = Math.Max(0, treble - previousTreble);
            float levelRise = Math.Max(0, level - previousLevel);
            if (trebleRatio >= 1.38F &&
                trebleRise + levelRise >= 0.0025F &&
                MillisecondsSince(lastTransientAt, now) >= 95)
            {
                transientStrength = Math.Clamp(
                    ((trebleRatio - 1.22F) / 1.7F) + ((trebleRise + levelRise) * 5F),
                    0.12F,
                    1F);
                lastTransientAt = now;
            }
        }

        averageLevel = SmoothBaseline(averageLevel, level);
        averageBass = SmoothBaseline(averageBass, bass);
        averageTreble = SmoothBaseline(averageTreble, treble);
        previousLevel = level;
        previousBass = bass;
        previousTreble = treble;
        completedWindows++;

        lock (sync)
        {
            snapshot = new LiveAudioSnapshot(
                true,
                ToDisplayLevel(level),
                ToDisplayLevel(bass),
                ToDisplayLevel(treble),
                kickStrength > 0 ? kickStrength : snapshot.KickStrength,
                transientStrength > 0 ? transientStrength : snapshot.TransientStrength,
                lastKickAt,
                lastTransientAt,
                kickCount,
                now);
        }

        samplesInWindow = 0;
        totalSquares = 0;
        bassSquares = 0;
        trebleSquares = 0;
    }

    private static float SmoothBaseline(float current, float value)
    {
        float speed = value < current ? 0.035F : 0.012F;
        return current + ((value - current) * speed);
    }

    private static float ToDisplayLevel(float rms)
    {
        if (rms <= 0.00001F)
        {
            return 0;
        }

        float decibels = 20F * MathF.Log10(rms);
        return Math.Clamp((decibels + 55F) / 45F, 0F, 1F);
    }

    private static double MillisecondsSince(long previous, long now)
    {
        return previous == 0 ? double.MaxValue : (now - previous) * 1000D / Stopwatch.Frequency;
    }
}
