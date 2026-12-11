using System.Diagnostics;
using KaraokeLightingController;

namespace KaraokeLightingStudio;

public sealed record StudioFixtureState(
    long PositionMs,
    string Section,
    RgbColor Left,
    RgbColor Right,
    RgbColor Centre,
    MovingHeadLook MovingHead,
    byte[] DmxSlots,
    bool Finished);

public sealed class StudioPlaybackModel
{
    private const int SimulationStepMs = 33;

    private readonly PreparedLightShow show;
    private MovingHeadDirector movingHead = new();
    private long simulatedThroughMs = -1;

    public StudioPlaybackModel(PreparedLightShow show)
    {
        this.show = show ?? throw new ArgumentNullException(nameof(show));
    }

    public StudioFixtureState At(long positionMs)
    {
        long clampedPosition = Math.Clamp(positionMs, 0, Math.Max(0, show.Track.DurationMs));
        if (clampedPosition < simulatedThroughMs)
        {
            ResetMovingHead();
        }

        LightingCommand command = show.PerformanceMode.Equals("music", StringComparison.OrdinalIgnoreCase)
            ? LightingCommand.Music
            : LightingCommand.Karaoke;

        MovingHeadLook head = MovingHeadLook.DarkCentre;
        long nextMs = simulatedThroughMs < 0 ? 0 : simulatedThroughMs + SimulationStepMs;
        while (nextMs < clampedPosition)
        {
            SideWashScene intermediate = PreparedShowPlayer.At(show, nextMs);
            head = movingHead.Current(command, intermediate, 0, ToStopwatchTicks(nextMs));
            simulatedThroughMs = nextMs;
            nextMs += SimulationStepMs;
        }

        SideWashScene scene = PreparedShowPlayer.At(show, clampedPosition);
        head = movingHead.Current(command, scene, 0, ToStopwatchTicks(clampedPosition));
        simulatedThroughMs = clampedPosition;
        byte[] dmx = RigDmxMapper.BuildRig(scene.Left, scene.Right, head);

        return new StudioFixtureState(
            clampedPosition,
            scene.Section,
            scene.Left,
            scene.Right,
            default,
            head,
            dmx,
            scene.Finished);
    }

    public void ResetMovingHead()
    {
        movingHead = new MovingHeadDirector();
        simulatedThroughMs = -1;
    }

    private static long ToStopwatchTicks(long milliseconds)
    {
        return (long)Math.Round(milliseconds * Stopwatch.Frequency / 1000D);
    }
}
