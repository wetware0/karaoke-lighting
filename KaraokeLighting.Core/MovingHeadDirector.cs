using System.Diagnostics;

namespace KaraokeLightingController;

public enum MovingHeadMotionProfile
{
    Drift,
    Flow,
    Energy
}

public sealed class MovingHeadDirector
{
    private const double Tau = Math.PI * 2D;
    private const int WheelSettleMilliseconds = 600;
    private long activePerformanceStart = -1;
    private long lastUpdateAt;
    private long wheelChangedAt;
    private double panPhase;
    private double tiltPhase;
    private double panAmplitude;
    private double tiltAmplitude;
    private string wheelKey = string.Empty;
    private byte colourWheel;
    private byte goboWheel;

    public MovingHeadMotionProfile? ActiveProfile { get; private set; }

    public MovingHeadLook Current(
        LightingCommand command,
        SideWashScene sideWash,
        long performanceStartedAt,
        long now)
    {
        if (command == LightingCommand.Photobooth)
        {
            Reset();
            return MovingHeadLook.PhotoboothWhite;
        }

        if (command is not (LightingCommand.Karaoke or LightingCommand.Music))
        {
            Reset();
            return MovingHeadLook.DarkCentre;
        }

        int strongest = Math.Max(
            Strongest(sideWash),
            sideWash.BackgroundStrobeActive ? 5 : 0);
        if (strongest < 5)
        {
            ActiveProfile = null;
            return MovingHeadLook.DarkCentre;
        }

        if (activePerformanceStart != performanceStartedAt)
        {
            StartPerformance(performanceStartedAt, now);
        }

        long elapsedMs = (long)Stopwatch.GetElapsedTime(performanceStartedAt, now).TotalMilliseconds;
        MovingHeadMotionProfile profile = ProfileFor(command, sideWash.Section);
        MotionSettings settings = SettingsFor(command, profile);
        double energySpeed = 0.85D + (0.35D * strongest / 255D);
        settings = settings with { CycleSeconds = settings.CycleSeconds / energySpeed };
        ActiveProfile = profile;
        AdvanceMotion(now, settings);

        string nextWheelKey = sideWash.BackgroundStrobeActive
            ? "authored-strobe"
            : string.IsNullOrWhiteSpace(sideWash.Section)
                ? $"ambient-{elapsedMs / 30000}"
                : sideWash.Section.Trim().ToLowerInvariant();
        if (!string.Equals(wheelKey, nextWheelKey, StringComparison.Ordinal))
        {
            wheelKey = nextWheelKey;
            colourWheel = sideWash.BackgroundStrobeActive
                ? (byte)5
                : ClosestCleanColour(SelectColour(sideWash, nextWheelKey));
            goboWheel = sideWash.BackgroundStrobeActive
                ? (byte)0
                : SelectGobo(profile, nextWheelKey);
            wheelChangedAt = now;
        }

        byte pan = ClampDmx(128D + (panAmplitude * Math.Sin(panPhase)));
        byte tilt = ClampDmx(200D + (tiltAmplitude * Math.Sin(tiltPhase)));
        bool wheelSettling = Stopwatch.GetElapsedTime(wheelChangedAt, now).TotalMilliseconds <
            WheelSettleMilliseconds;
        float brightnessScale = command == LightingCommand.Karaoke ? 0.12F : 0.18F;
        byte maximum = command == LightingCommand.Karaoke ? (byte)38 : (byte)52;
        byte dimmer = wheelSettling
            ? (byte)0
            : sideWash.BackgroundStrobeActive
                ? sideWash.BackgroundStrobeDimmer
                : (byte)Math.Clamp((int)Math.Round(strongest * brightnessScale), 8, maximum);
        byte strobe = sideWash.BackgroundStrobeActive
            ? sideWash.BackgroundStrobeDimmer > 0
                ? sideWash.BackgroundStrobeValue
                : (byte)255
            : dimmer > 0
                ? (byte)255
                : (byte)0;

        return new MovingHeadLook(
            pan,
            tilt,
            colourWheel,
            goboWheel,
            strobe,
            dimmer,
            settings.PanTiltSpeed,
            0);
    }

    internal static MovingHeadMotionProfile ProfileFor(
        LightingCommand command,
        string section)
    {
        string name = section.ToLowerInvariant();
        if (ContainsAny(name, "solo", "hard rock", "opera", "drum", "drive", "stadium", "play by play", "argument"))
        {
            return MovingHeadMotionProfile.Energy;
        }

        if (ContainsAny(name, "intro", "opening", "verse", "ballad", "lament", "reminiscence", "fade", "plea", "smoky"))
        {
            return MovingHeadMotionProfile.Drift;
        }

        return command == LightingCommand.Karaoke
            ? MovingHeadMotionProfile.Drift
            : MovingHeadMotionProfile.Flow;
    }

    internal static byte ClosestCleanColour(RgbColor colour)
    {
        int maximum = Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue));
        int minimum = Math.Min(colour.Red, Math.Min(colour.Green, colour.Blue));
        if (maximum < 8 || maximum - minimum < maximum * 0.18)
        {
            return 0;
        }

        float hue = colour.ToDrawingColor().GetHue();
        (float Hue, byte Dmx)[] slots =
        [
            (0F, 15),
            (30F, 55),
            (60F, 45),
            (120F, 25),
            (195F, 65),
            (240F, 35),
            (320F, 75)
        ];
        return slots.MinBy(slot => HueDistance(hue, slot.Hue)).Dmx;
    }

    private void StartPerformance(long performanceStartedAt, long now)
    {
        activePerformanceStart = performanceStartedAt;
        lastUpdateAt = now;
        wheelChangedAt = now;
        panPhase = 0D;
        tiltPhase = Math.PI / 2D;
        panAmplitude = 0D;
        tiltAmplitude = 0D;
        wheelKey = string.Empty;
        colourWheel = 0;
        goboWheel = 0;
    }

    private void AdvanceMotion(long now, MotionSettings settings)
    {
        double elapsedSeconds = Math.Clamp(
            Stopwatch.GetElapsedTime(lastUpdateAt, now).TotalSeconds,
            0D,
            0.25D);
        lastUpdateAt = now;

        panPhase = NormalizePhase(panPhase + (Tau * elapsedSeconds / settings.CycleSeconds));
        tiltPhase = NormalizePhase(
            tiltPhase + (Tau * elapsedSeconds * settings.TiltRate / settings.CycleSeconds));
        double blend = 1D - Math.Exp(-elapsedSeconds / 1.5D);
        panAmplitude += (settings.PanAmplitude - panAmplitude) * blend;
        tiltAmplitude += (settings.TiltAmplitude - tiltAmplitude) * blend;
    }

    private static MotionSettings SettingsFor(
        LightingCommand command,
        MovingHeadMotionProfile profile)
    {
        bool karaoke = command == LightingCommand.Karaoke;
        return profile switch
        {
            MovingHeadMotionProfile.Drift => new MotionSettings(
                karaoke ? 30D : 25D,
                karaoke ? 30D : 34D,
                karaoke ? 6D : 8D,
                1.8D,
                150),
            MovingHeadMotionProfile.Energy => new MotionSettings(
                karaoke ? 17D : 11D,
                karaoke ? 34D : 40D,
                karaoke ? 8D : 12D,
                2.7D,
                45),
            _ => new MotionSettings(
                karaoke ? 24D : 17D,
                karaoke ? 32D : 38D,
                karaoke ? 7D : 10D,
                2.2D,
                90)
        };
    }

    private static RgbColor SelectColour(SideWashScene scene, string key)
    {
        bool chooseLeft = (StableHash(key) & 1) == 0;
        RgbColor selected = chooseLeft ? scene.Left : scene.Right;
        RgbColor alternate = chooseLeft ? scene.Right : scene.Left;
        return Strongest(selected) >= 8 ? selected : alternate;
    }

    private static byte SelectGobo(MovingHeadMotionProfile profile, string key)
    {
        if (profile == MovingHeadMotionProfile.Drift)
        {
            return 0;
        }

        byte[] flowGobos = [11, 19, 27];
        byte[] energyGobos = [27, 35, 43, 51];
        byte[] choices = profile == MovingHeadMotionProfile.Energy ? energyGobos : flowGobos;
        return choices[(int)(StableHash(key) % (uint)choices.Length)];
    }

    private static bool ContainsAny(string value, params string[] candidates)
    {
        return candidates.Any(candidate => value.Contains(candidate, StringComparison.Ordinal));
    }

    private static uint StableHash(string value)
    {
        uint hash = 2166136261;
        foreach (char character in value)
        {
            hash ^= character;
            hash *= 16777619;
        }
        return hash;
    }

    private static int Strongest(SideWashScene scene)
    {
        return Math.Max(Strongest(scene.Left), Strongest(scene.Right));
    }

    private static int Strongest(RgbColor colour)
    {
        return Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue));
    }

    private static float HueDistance(float first, float second)
    {
        float difference = Math.Abs(first - second);
        return Math.Min(difference, 360F - difference);
    }

    private static byte ClampDmx(double value)
    {
        return (byte)Math.Clamp((int)Math.Round(value), 0, 255);
    }

    private static double NormalizePhase(double value)
    {
        return value >= Tau ? value % Tau : value;
    }

    private void Reset()
    {
        activePerformanceStart = -1;
        lastUpdateAt = 0;
        wheelKey = string.Empty;
        ActiveProfile = null;
    }

    private readonly record struct MotionSettings(
        double CycleSeconds,
        double PanAmplitude,
        double TiltAmplitude,
        double TiltRate,
        byte PanTiltSpeed);
}
