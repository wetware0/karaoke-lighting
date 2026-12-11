using System.Diagnostics;

namespace KaraokeLightingController;

public readonly record struct SideWashScene(
    RgbColor Left,
    RgbColor Right,
    bool Finished,
    string Section = "",
    float LiveAccentScale = 1F,
    bool BackgroundStrobeActive = false,
    byte BackgroundStrobeDimmer = 0,
    byte BackgroundStrobeValue = 0,
    bool SingerBlackoutActive = false);

public sealed class PreparedShowPlayer
{
    internal const int StrobePreparationMilliseconds = 2500;
    internal const int MaximumStrobeDurationMilliseconds = 10000;
    internal const int StrobeCooldownMilliseconds = 10000;
    internal const byte MaximumStrobeIntensity = 255;
    internal const byte MaximumHardwareStrobeValue = 249;
    private const float StrobeSideWashScale = 0.05F;

    private readonly PreparedLightShow show;
    private readonly long startedAt;
    private readonly LightingCommand performanceCommand;

    public PreparedShowPlayer(PreparedLightShow show, long startedAt)
        : this(
            show,
            startedAt,
            show.PerformanceMode.Equals("music", StringComparison.OrdinalIgnoreCase)
                ? LightingCommand.Music
                : LightingCommand.Karaoke)
    {
    }

    public PreparedShowPlayer(
        PreparedLightShow show,
        long startedAt,
        LightingCommand performanceCommand)
    {
        this.show = show;
        this.startedAt = startedAt;
        this.performanceCommand = performanceCommand;
    }

    public SideWashScene Current()
    {
        long elapsedMs = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        return At(show, elapsedMs, performanceCommand);
    }

    public static SideWashScene At(PreparedLightShow show, long elapsedMs)
    {
        LightingCommand command = show.PerformanceMode.Equals("music", StringComparison.OrdinalIgnoreCase)
            ? LightingCommand.Music
            : LightingCommand.Karaoke;
        return At(show, elapsedMs, command);
    }

    public static SideWashScene At(
        PreparedLightShow show,
        long elapsedMs,
        LightingCommand performanceCommand)
    {
        ArgumentNullException.ThrowIfNull(show);
        elapsedMs = Math.Max(0, elapsedMs);
        if (elapsedMs >= show.Track.DurationMs || show.Analysis.Energy.Length == 0)
        {
            return new SideWashScene(default, default, true);
        }

        if (show.Analysis.SampleIntervalMs <= 0)
        {
            return new SideWashScene(default, default, true);
        }

        int energyIndex = Math.Clamp(
            (int)(elapsedMs / show.Analysis.SampleIntervalMs),
            0,
            show.Analysis.Energy.Length - 1);
        float energy = show.Analysis.Energy[energyIndex];
        float maximum = performanceCommand == LightingCommand.Music
            ? 0.78F
            : 0.65F;
        float level = 0.10F + (energy * maximum);

        RgbColor primary = show.Palette.ElementAtOrDefault(0);
        RgbColor secondary = show.Palette.ElementAtOrDefault(1);
        if (secondary == default)
        {
            secondary = PaletteBuilder.Secondary(primary);
        }

        string sectionName = string.Empty;
        int swapIntervalMs = 16000;
        float liveAccentScale = 1F;
        PreparedLightingSection? section = show.Sections
            .LastOrDefault(candidate => elapsedMs >= candidate.StartMs && elapsedMs < candidate.EndMs);
        if (section is not null)
        {
            primary = section.Primary;
            secondary = section.Secondary;
            level = Math.Clamp(level * section.Intensity, 0F, 1F);
            sectionName = section.Name;
            swapIntervalMs = Math.Max(250, section.SwapIntervalMs);
            liveAccentScale = Math.Clamp(section.LiveAccentScale, 0F, 2F);
        }

        bool swapped = (elapsedMs / swapIntervalMs) % 2 == 1;
        RgbColor leftBase = swapped ? secondary : primary;
        RgbColor rightBase = swapped ? primary : secondary;
        int beatIndex = Array.BinarySearch(show.Analysis.BeatsMs, elapsedMs);
        if (beatIndex < 0)
        {
            beatIndex = ~beatIndex;
        }

        bool onBeat = beatIndex < show.Analysis.BeatsMs.Length &&
            Math.Abs(show.Analysis.BeatsMs[beatIndex] - elapsedMs) <= 110;
        if (!onBeat && beatIndex > 0)
        {
            beatIndex--;
            onBeat = Math.Abs(show.Analysis.BeatsMs[beatIndex] - elapsedMs) <= 110;
        }

        float leftLevel = level;
        float rightLevel = level;
        if (onBeat)
        {
            if ((beatIndex & 1) == 0)
            {
                leftLevel = Math.Min(1F, level + 0.22F);
            }
            else
            {
                rightLevel = Math.Min(1F, level + 0.22F);
            }
        }

        RgbColor left = Scale(leftBase, leftLevel);
        RgbColor right = Scale(rightBase, rightLevel);
        foreach (PreparedLightingEvent lightingEvent in show.Events)
        {
            float eventLevel = EventLevel(lightingEvent, elapsedMs);
            if (eventLevel <= 0)
            {
                continue;
            }

            left = Mix(left, lightingEvent.Color, eventLevel);
            right = Mix(right, lightingEvent.Color, eventLevel);
            sectionName = lightingEvent.Name;
        }

        BackgroundStrobeFrame strobe = BackgroundStrobeAt(show.StrobeBursts, elapsedMs);
        if (strobe.Started && strobe.IncludesSinger)
        {
            sectionName = strobe.Name;
        }
        if (strobe.Started)
        {
            left = Scale(left, StrobeSideWashScale);
            right = Scale(right, StrobeSideWashScale);
        }

        return new SideWashScene(
            left,
            right,
            false,
            sectionName,
            liveAccentScale,
            strobe.Active,
            strobe.Dimmer,
            strobe.StrobeValue,
            strobe.Started && strobe.IncludesSinger);
    }

    internal static BackgroundStrobeFrame BackgroundStrobeAt(
        PreparedStrobeBurst[]? bursts,
        long elapsedMs)
    {
        if (bursts is null || bursts.Length == 0)
        {
            return default;
        }

        long previousAcceptedEnd = long.MinValue;
        foreach (PreparedStrobeBurst? burst in bursts.OrderBy(candidate => candidate?.StartMs ?? long.MaxValue))
        {
            bool backgroundOnly = string.Equals(
                burst?.Fixture,
                "background",
                StringComparison.OrdinalIgnoreCase);
            bool frontPair = string.Equals(
                burst?.Fixture,
                "frontPair",
                StringComparison.OrdinalIgnoreCase) || string.Equals(
                burst?.Fixture,
                "disco",
                StringComparison.OrdinalIgnoreCase);
            if (burst is null ||
                burst.StartMs < 0 ||
                burst.DurationMs <= 0 ||
                burst.StartMs > long.MaxValue - MaximumStrobeDurationMilliseconds ||
                (!backgroundOnly && !frontPair))
            {
                continue;
            }

            int durationMs = Math.Min(burst.DurationMs, MaximumStrobeDurationMilliseconds);
            if (previousAcceptedEnd != long.MinValue &&
                burst.StartMs < previousAcceptedEnd + StrobeCooldownMilliseconds)
            {
                continue;
            }
            previousAcceptedEnd = burst.StartMs + durationMs;

            long preparationStart = Math.Max(0, burst.StartMs - StrobePreparationMilliseconds);
            long endMs = burst.StartMs + durationMs;
            if (elapsedMs < preparationStart || elapsedMs >= endMs)
            {
                continue;
            }

            if (elapsedMs < burst.StartMs)
            {
                return new BackgroundStrobeFrame(true, false, 0, 0, burst.Name, frontPair);
            }

            byte intensity = Math.Min(burst.Intensity, MaximumStrobeIntensity);
            return new BackgroundStrobeFrame(
                true,
                true,
                intensity,
                Math.Min(burst.StrobeValue, MaximumHardwareStrobeValue),
                burst.Name,
                frontPair);
        }

        return default;
    }

    private static float EventLevel(PreparedLightingEvent lightingEvent, long elapsedMs)
    {
        long ageMs = elapsedMs - lightingEvent.AtMs;
        if (ageMs < 0)
        {
            return 0;
        }

        float envelope;
        if (lightingEvent.AttackMs > 0 && ageMs < lightingEvent.AttackMs)
        {
            envelope = ageMs / (float)lightingEvent.AttackMs;
        }
        else
        {
            long decayAge = ageMs - Math.Max(0, lightingEvent.AttackMs);
            if (lightingEvent.DecayMs <= 0 || decayAge >= lightingEvent.DecayMs)
            {
                return 0;
            }
            float remaining = 1F - (decayAge / (float)lightingEvent.DecayMs);
            envelope = remaining * remaining;
        }

        return Math.Clamp(envelope * lightingEvent.Strength, 0F, 1F);
    }

    private static RgbColor Mix(RgbColor source, RgbColor target, float amount)
    {
        float mix = Math.Clamp(amount, 0F, 1F);
        return new RgbColor(
            Blend(source.Red, target.Red, mix),
            Blend(source.Green, target.Green, mix),
            Blend(source.Blue, target.Blue, mix));
    }

    private static byte Blend(byte source, byte target, float amount)
    {
        return (byte)Math.Clamp(
            (int)Math.Round(source + ((target - source) * amount)),
            0,
            255);
    }

    private static RgbColor Scale(RgbColor color, float level)
    {
        return new RgbColor(
            (byte)Math.Clamp((int)Math.Round(color.Red * level), 0, 255),
            (byte)Math.Clamp((int)Math.Round(color.Green * level), 0, 255),
            (byte)Math.Clamp((int)Math.Round(color.Blue * level), 0, 255));
    }
}

internal readonly record struct BackgroundStrobeFrame(
    bool Active,
    bool Started,
    byte Dimmer,
    byte StrobeValue,
    string Name,
    bool IncludesSinger);
