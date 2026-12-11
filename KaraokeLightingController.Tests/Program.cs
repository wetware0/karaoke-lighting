using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Net;
using KaraokeLightingController;
using NAudio.Wave;

List<string> failures = [];
Environment.SetEnvironmentVariable(
    "KARAOKE_LIGHTING_CONFIG",
    Path.Combine(AppContext.BaseDirectory, "lighting-settings.json"));

Check(ControllerCommandLine.IsShutdown(["shutdown"]), "shutdown command");
Check(ControllerCommandLine.IsShutdown(["ShUtDoWn", "ignored"]), "shutdown command is case insensitive");
Check(!ControllerCommandLine.IsShutdown([]), "empty command is not shutdown");
Check(!ControllerCommandLine.IsShutdown(["blackout"]), "blackout does not shut down the resident controller");

ControllerCommandServer disposableCommandServer = new();
disposableCommandServer.Dispose();
disposableCommandServer.Dispose();
Check(true, "command server cleanup is idempotent");

byte[] packet = ArtNetPacket.Build(0, new byte[] { 1, 2, 3, 0 }, 7);
Check(Encoding.ASCII.GetString(packet, 0, 8) == "Art-Net\0", "Art-Net header");
Check(packet[8] == 0x00 && packet[9] == 0x50, "ArtDMX opcode");
Check(packet[10] == 0x00 && packet[11] == 0x0E, "protocol version 14");
Check(packet[12] == 7, "sequence");
Check(packet[14] == 0 && packet[15] == 0, "universe 0");
Check(packet[16] == 0 && packet[17] == 4, "even four-slot payload");
Check(packet[18] == 1 && packet[19] == 2 && packet[20] == 3, "RGB at address 1");

byte[] offsetSlots = new byte[12];
offsetSlots[9] = 10;
offsetSlots[10] = 20;
offsetSlots[11] = 30;
byte[] offsetPacket = ArtNetPacket.Build(258, offsetSlots, 1);
Check(offsetPacket[14] == 2 && offsetPacket[15] == 1, "little-endian port address");
Check(offsetPacket[16] == 0 && offsetPacket[17] == 12, "offset payload length");
Check(offsetPacket[27] == 10 && offsetPacket[28] == 20 && offsetPacket[29] == 30, "RGB at address 10");

LightingOptions named = LightingOptions.Parse([
    "--title", "Song", "--artist", "Singer", "--file", "C:\\Music\\song.mp3",
    "--cover-url", "https://example.test/cover.jpg", "--host", "127.0.0.1",
    "--universe", "2"
]);
Check(named.Title == "Song" && named.Artist == "Singer", "named metadata");
Check(named.Universe == 2, "named DMX settings");

LightingConfiguration loadedConfiguration = LightingConfiguration.Load();
Check(loadedConfiguration.SchemaVersion == 1, "versioned controller configuration");
Check(
    loadedConfiguration.SourceRoots.Length == 2 &&
    loadedConfiguration.SourceRoots.Any(root => root.Mode == MediaSourceMode.Music) &&
    loadedConfiguration.SourceRoots.Any(root => root.Mode == MediaSourceMode.Karaoke),
    "music and karaoke source roots load from configuration");
Check(loadedConfiguration.ShowRoot == @"C:\KaraokeLightingExample\Shows", "show root loads from configuration");
Check(loadedConfiguration.Output.Mode == DmxOutputMode.ArtNet, "example configuration uses Art-Net");
Check(loadedConfiguration.Output.FtdiSerialNumber == "YOUR_FTDI_SERIAL", "example FTDI serial loads from configuration");
Check(
    loadedConfiguration.Safety.StaleStateTimeoutMilliseconds == 2000 &&
    loadedConfiguration.Safety.PhotoboothTimeoutSeconds == 60 &&
    loadedConfiguration.Safety.BlackoutShutdownMinutes == 20,
    "controller safety timers load from configuration");
Check(
    loadedConfiguration.BackgroundSpot == new BackgroundSpotConfiguration(40, 255, 600),
    "background spot position and timeout load from configuration");

Check(
    PlaybackHook.TryParse(
        [
            "start", "music", "ABBA", "Chiquitita", @"C:\Music\Chiquitita.flac",
            "https://example.test/cover.jpg", "0", "0"
        ],
        loadedConfiguration,
        out PlaybackHook? startHook) &&
    startHook?.Kind == PlaybackHookKind.Start &&
    startHook.Track?.Command == LightingCommand.Music &&
    startHook.Track.Artist == "ABBA" &&
    startHook.PositionMilliseconds == 0 &&
    startHook.DurationMilliseconds == 0,
    "Digital Center start hook accepts an unknown initial duration");
Check(
    PlaybackHook.TryParse(
        ["pause", "2730", "152816"],
        loadedConfiguration,
        out PlaybackHook? pauseHook) &&
    pauseHook?.Kind == PlaybackHookKind.Pause &&
    pauseHook.PositionMilliseconds == 2730 &&
    pauseHook.DurationMilliseconds == 152816,
    "Digital Center pause hook reads millisecond position and duration");
Check(
    PlaybackHook.TryParse(
        [
            "resume", "karaoke", "Justin Bieber", "2 Much", @"C:\Karaoke\2 Much.instrumental.mp3",
            "https://example.test/cover.jpg", "53205", "152816"
        ],
        loadedConfiguration,
        out PlaybackHook? resumeHook) &&
    resumeHook?.Kind == PlaybackHookKind.Resume &&
    resumeHook.Track?.Command == LightingCommand.Karaoke &&
    resumeHook.PositionMilliseconds == 53205 &&
    resumeHook.DurationMilliseconds == 152816,
    "Digital Center resume hook carries track metadata and a new position");
Check(
    PlaybackHook.TryParse(["stop"], loadedConfiguration, out PlaybackHook? stopHook) &&
    stopHook?.Kind == PlaybackHookKind.Stop,
    "Digital Center stop hook needs no placeholders");
CheckThrows<ArgumentException>(
    () => PlaybackHook.TryParse(["pause", "-1", "1000"], loadedConfiguration, out _),
    "Digital Center hook rejects a negative position");

ShowPathResolution? musicShowPath = ShowPathResolver.Resolve(
    @"C:\KaraokeLightingExample\Music\ABBA\ABBA - ABBA - Chiquitita.flac",
    "ABBA",
    "Chiquitita",
    loadedConfiguration.SourceRoots.Select(root => root.Path),
    loadedConfiguration.ShowRoot);
ShowPathResolution? karaokeShowPath = ShowPathResolver.Resolve(
    @"c:\KARAOKELIGHTINGEXAMPLE\karaoke\ABBA\ABBA - ABBA - Chiquitita.instrumental.mp3",
    "ABBA",
    "Chiquitita",
    loadedConfiguration.SourceRoots.Select(root => root.Path),
    loadedConfiguration.ShowRoot);
Check(musicShowPath is not null && karaokeShowPath is not null, "configured source roots resolve");
Check(
    musicShowPath?.ShowPath == @"C:\KaraokeLightingExample\Shows\ABBA\ABBA - Chiquitita.klshow.json",
    "friendly show path preserves folder and artist-title filename");
Check(
    musicShowPath?.ShowPath.Equals(karaokeShowPath?.ShowPath, StringComparison.OrdinalIgnoreCase) == true,
    "music and karaoke copies resolve to one mode-neutral show");
Check(
    ShowPathResolver.Resolve(
        @"D:\outside\ABBA\song.flac",
        "ABBA",
        "Chiquitita",
        loadedConfiguration.SourceRoots.Select(root => root.Path),
        loadedConfiguration.ShowRoot) is null,
    "unmatched source root falls back without a prepared show");
ShowPathResolution? longestRoot = ShowPathResolver.Resolve(
    @"C:\KaraokeLightingExample\Music\ABBA\song.flac",
    "AC/DC",
    "Song: One",
    [@"C:\KaraokeLightingExample", @"C:\KaraokeLightingExample\Music"],
    @"D:\shows");
Check(
    longestRoot?.SourceRoot == @"C:\KaraokeLightingExample\Music" && longestRoot.RelativeFolder == "ABBA",
    "longest matching source root wins");
Check(
    longestRoot?.ShowPath == @"D:\shows\ABBA\AC_DC - Song_ One.klshow.json",
    "friendly path replaces invalid filename characters");
Check(
    ShowPathResolver.FriendlyBaseName("ABBA", "Voulez‐vous") == "ABBA - Voulez-vous",
    "friendly path converts Unicode hyphens to ASCII");
Check(
    ShowPathResolver.FriendlyBaseName("Queen", "The Fairy Feller’s Master‐Stroke") ==
        "Queen - The Fairy Feller's Master-Stroke",
    "friendly path converts curly apostrophes and Unicode hyphens to ASCII");
Check(
    ShowPathResolver.FriendlyBaseName("Artist", "Song “Live”") == "Artist - Song 'Live'",
    "friendly path converts curly double quotes to portable ASCII apostrophes");
Check(
    ShowPathResolver.FriendlyBaseName("Queen", "The Invisible Man (12′′ version)") ==
        "Queen - The Invisible Man (12'' version)",
    "friendly path converts prime marks to ASCII apostrophes");
Check(
    PortableShowLibrary.DurationsMatch(324402, 324450),
    "near-identical music and karaoke durations are compatible");
Check(
    !PortableShowLibrary.DurationsMatch(300000, 324450),
    "wrong-duration recording is rejected");

string configurationTestFolder = Path.Combine(
    Path.GetTempPath(),
    $"karaoke-lighting-config-{Guid.NewGuid():N}");
Directory.CreateDirectory(configurationTestFolder);
try
{
    string selectablePath = Path.Combine(configurationTestFolder, "selectable.json");
    File.WriteAllText(
        selectablePath,
        """
        {
          "schemaVersion": 1,
          "sourceRoots": [
            { "mode": "music", "path": "C:\\Media\\Music" },
            { "mode": "karaoke", "path": "C:\\Media\\Karaoke" }
          ],
          "showRoot": "C:\\Shows",
          "output": {
            "mode": "ftdi",
            "ftdiSerialNumber": "TEST123",
            "artNetHost": "127.0.0.1",
            "artNetUniverse": 4
          },
          "backgroundSpot": {
            "pan": 41,
            "tilt": 254,
            "movementSpeed": 70,
            "timeoutSeconds": 90
          },
          "safety": {
            "staleStateTimeoutMilliseconds": 1500,
            "photoboothTimeoutSeconds": 75,
            "blackoutShutdownMinutes": 30
          }
        }
        """);
    LightingConfiguration selectable = LightingConfiguration.Load(selectablePath);
    Check(selectable.Output.Mode == DmxOutputMode.Ftdi, "configuration selects FTDI without recompilation");
    Check(selectable.SourceRoots[1].Path == @"C:\Media\Karaoke", "configuration accepts movable source roots");
    Check(selectable.Safety.PhotoboothTimeoutSeconds == 75, "photobooth timeout is configurable");
    Check(selectable.Safety.BlackoutShutdownMinutes == 30, "blackout shutdown is configurable");
    Check(
        selectable.BackgroundSpot == new BackgroundSpotConfiguration(41, 254, 90) { MovementSpeed = 70 },
        "background spot position and timeout are configurable");

    string legacyPath = Path.Combine(configurationTestFolder, "legacy-without-idle-shutdown.json");
    File.WriteAllText(
        legacyPath,
        """
        {
          "schemaVersion": 1,
          "sourceRoots": [
            { "mode": "music", "path": "C:\\Media\\Music" },
            { "mode": "karaoke", "path": "C:\\Media\\Karaoke" }
          ],
          "showRoot": "C:\\Shows",
          "output": {
            "mode": "ftdi",
            "ftdiSerialNumber": "TEST123",
            "artNetHost": "127.0.0.1",
            "artNetUniverse": 0
          },
          "safety": {
            "staleStateTimeoutMilliseconds": 2000,
            "photoboothTimeoutSeconds": 60
          }
        }
        """);
    LightingConfiguration legacy = LightingConfiguration.Load(legacyPath);
    Check(
        legacy.Safety.BlackoutShutdownMinutes == 20,
        "an existing configuration without blackoutShutdownMinutes uses the safe default");
    Check(
        legacy.BackgroundSpot == new BackgroundSpotConfiguration(40, 255, 600),
        "an existing configuration without backgroundSpot uses calibrated defaults");

    LightingOptions overridden = LightingOptions.Parse(
        ["manual", "--host", "192.168.1.50", "--universe", "7"],
        selectable);
    Check(overridden.Host == "192.168.1.50" && overridden.Universe == 7, "command-line Art-Net override");
    Check(selectable.Output.ArtNetUniverse == 4, "command-line override does not mutate loaded configuration");

    string invalidPath = Path.Combine(configurationTestFolder, "invalid.json");
    File.WriteAllText(
        invalidPath,
        """
        {
          "schemaVersion": 1,
          "sourceRoots": [{ "mode": "music", "path": "relative" }],
          "showRoot": "relative",
          "output": {
            "mode": "artNet",
            "ftdiSerialNumber": "TEST123",
            "artNetHost": "127.0.0.1",
            "artNetUniverse": 0
          },
          "safety": {
            "staleStateTimeoutMilliseconds": 2000,
            "photoboothTimeoutSeconds": 60
          }
        }
        """);
    CheckThrows<LightingConfigurationException>(
        () => LightingConfiguration.Load(invalidPath),
        "relative roots fail configuration validation");

    string friendlyShowPath = Path.Combine(configurationTestFolder, "Artist - Title.klshow.json");
    string friendlyCuePath = ShowLibrary.CuePathForShow(friendlyShowPath);
    File.WriteAllText(friendlyCuePath, "hand-authored cue sentinel");
    PreparedLightShow portableShow = new(
        1,
        "test",
        "music",
        new PreparedTrack("Artist", "Title", "track.flac", "first-hash", 1000),
        [new RgbColor(100, 20, 10), new RgbColor(10, 20, 100)],
        new PreparedAudioAnalysis(100, [0.2F], [], []))
    {
        SourceFingerprints =
        [
            new PreparedSourceFingerprint("first-hash", 1000, "track.flac"),
            new PreparedSourceFingerprint("second-hash", 1000, "track.instrumental.mp3")
        ]
    };
    await ShowLibrary.SaveToPathAsync(portableShow, friendlyShowPath);
    PreparedLightShow? portableReload = await ShowLibrary.LoadAsync(friendlyShowPath);
    Check(File.ReadAllText(friendlyCuePath) == "hand-authored cue sentinel", "show rebuild preserves cue file");
    Check(portableReload?.SourceFingerprints.Length == 2, "one show stores several source fingerprints");
}
finally
{
    Directory.Delete(configurationTestFolder, true);
}

long idleStart = Stopwatch.GetTimestamp();
long NineteenMinutesFiftyNineSeconds =
    idleStart + (long)(Stopwatch.Frequency * TimeSpan.FromMinutes(19).Add(TimeSpan.FromSeconds(59)).TotalSeconds);
long TwentyMinutes = idleStart + (long)(Stopwatch.Frequency * TimeSpan.FromMinutes(20).TotalSeconds);
Check(
    !BlackoutIdleShutdown.HasExpired(idleStart, NineteenMinutesFiftyNineSeconds, 20),
    "blackout idle shutdown waits for its full timeout");
Check(
    BlackoutIdleShutdown.HasExpired(idleStart, TwentyMinutes, 20),
    "blackout idle shutdown expires at the configured timeout");

long frameTime = Stopwatch.GetTimestamp();
DmxFrameBuffer frameBuffer = new(RigDmxMapper.Blackout(), frameTime);
byte[] submittedFrame = Enumerable.Repeat((byte)25, RigDmxMapper.DmxSlotCount).ToArray();
frameBuffer.Submit(submittedFrame, frameTime);
byte[] freshFrame = frameBuffer.Snapshot(
    frameTime + (Stopwatch.Frequency / 2),
    2000,
    out bool freshWatchdog);
Check(!freshWatchdog && freshFrame.All(value => value == 25), "fresh FTDI frame remains active");
byte[] staleFrame = frameBuffer.Snapshot(
    frameTime + (Stopwatch.Frequency * 3),
    2000,
    out bool staleWatchdog);
Check(staleWatchdog, "stale FTDI frame trips watchdog");
Check(
    staleFrame[7] == 0 && staleFrame.Skip(11).All(value => value == 0),
    "FTDI watchdog produces rig blackout");

LightingConfiguration artNetFallbackConfiguration = loadedConfiguration with
{
    Output = loadedConfiguration.Output with { Mode = DmxOutputMode.ArtNet }
};
using (IDmxTransport configuredTransport = DmxTransportFactory.Create(artNetFallbackConfiguration))
{
    Check(configuredTransport is ArtNetSender, "transport factory selects configured Art-Net fallback");
    Check(configuredTransport.Description.Contains("universe 0", StringComparison.Ordinal), "transport diagnostics describe Art-Net output");
}

if (File.Exists(Path.Combine(Environment.SystemDirectory, "ftd2xx.dll")))
{
    IReadOnlyList<FtdiDeviceInfo> ftdiDevices = FtdiDmxTransport.FindDevices();
    Console.WriteLine(
        ftdiDevices.Count == 0
            ? "FTDI D2XX driver loaded; no FTDI device is currently connected."
            : $"FTDI D2XX devices: {string.Join(", ", ftdiDevices.Select(device => device.SerialNumber))}");
}

LightingConfiguration shortPhotobooth = loadedConfiguration with
{
    Safety = loadedConfiguration.Safety with { PhotoboothTimeoutSeconds = 1 }
};
RecordingDmxTransport recordingOutput = new();
using (LightingEngine engine = new(shortPhotobooth, recordingOutput))
{
    await engine.StartAsync(LightingOptions.Parse(["photobooth", "ignored"], shortPhotobooth));
    bool sawPhotobooth = SpinWait.SpinUntil(
        () => recordingOutput.ContainsFrame(IsPhotoboothFrame),
        1000);
    Thread.Sleep(650);
    await engine.ApplyArgumentsAsync(["photobooth", "restart", "ignored"]);
    Thread.Sleep(650);
    bool restartHeldWhite = recordingOutput.LatestMatches(IsPhotoboothFrame);
    bool sawSafetyBlackout = SpinWait.SpinUntil(
        () => recordingOutput.ContainsFrameAfter(IsPhotoboothFrame, IsBlackoutFrame),
        1800);
    if (!sawPhotobooth || !restartHeldWhite || !sawSafetyBlackout)
    {
        Console.WriteLine(recordingOutput.Describe());
    }
    Check(sawPhotobooth, "headless photobooth sends steady white without metadata");
    Check(restartHeldWhite, "a new photobooth command restarts the safety timer");
    Check(sawSafetyBlackout, "headless photobooth safety timer sends blackout");
}

LightingConfiguration shortSpot = loadedConfiguration with
{
    BackgroundSpot = loadedConfiguration.BackgroundSpot with { TimeoutSeconds = 1 }
};
RecordingDmxTransport spotOutput = new();
using (LightingEngine engine = new(shortSpot, spotOutput))
{
    await engine.StartAsync(LightingOptions.Parse(["spot"], shortSpot));
    bool sawSpot = SpinWait.SpinUntil(() => spotOutput.ContainsFrame(IsSpotFrame), 1000);
    Thread.Sleep(650);
    await engine.ApplyArgumentsAsync(["spot", "ignored"]);
    Thread.Sleep(650);
    bool restartHeldSpot = spotOutput.LatestMatches(IsSpotFrame);
    bool sawSafetyBlackout = SpinWait.SpinUntil(
        () => spotOutput.ContainsFrameAfter(IsSpotFrame, IsBlackoutFrame),
        1800);
    if (!sawSpot || !restartHeldSpot || !sawSafetyBlackout)
    {
        Console.WriteLine(spotOutput.Describe());
    }
    Check(sawSpot, "headless spot lights only the moving head without metadata");
    Check(restartHeldSpot, "a new spot command restarts the safety timer");
    Check(sawSafetyBlackout, "headless spot safety timer sends blackout");
}

RgbColor left = new(11, 22, 33);
RgbColor right = new(44, 55, 66);
byte[] rig = RigDmxMapper.BuildSideWash(left, right);
Check(rig.Length == 512, "full DMX universe");
Check(
    rig[0] == 128 && rig[2] == 200 && rig[7] == 0 && rig[8] == 255,
    "moving head held dark at safe rear-centre position");
Check(rig[11] == 11 && rig[12] == 22 && rig[13] == 33, "left PAR at d012");
Check(rig[14] == 44 && rig[15] == 55 && rig[16] == 66, "right PAR at d015");
Check(rig.Skip(17).Take(8).All(value => value == 0), "default centre PAR look is dark");

CentreParLook mappedCentre = new(201, 11, 22, 33, 44, 55, 0, 66);
byte[] centreRig = RigDmxMapper.BuildRig(left, right, mappedCentre, MovingHeadLook.DarkCentre);
Check(
    centreRig.Skip(17).Take(8).SequenceEqual(new byte[] { 201, 11, 22, 33, 44, 55, 0, 66 }),
    "HYUDJ channels map master, RGBW, strobe, direct-DMX program, and speed at d018");

CentreParLook photoboothCentre = CentreParDirector.Current(
    LightingCommand.Photobooth,
    new SideWashScene(new RgbColor(255, 255, 255), new RgbColor(255, 255, 255), false));
Check(
    photoboothCentre == CentreParLook.PhotoboothWhite &&
    photoboothCentre.MasterDimmer == 255 && photoboothCentre.White == 255 &&
    photoboothCentre.Strobe == 0 && photoboothCentre.Program == 0,
    "photobooth uses full steady white and keeps HYUDJ programs disabled");

CentreParLook karaokeCentre = CentreParDirector.Current(
    LightingCommand.Karaoke,
    new SideWashScene(new RgbColor(200, 10, 20), new RgbColor(20, 30, 200), false));
Check(
    karaokeCentre == CentreParLook.KaraokeSpot && karaokeCentre.White == 255 &&
    karaokeCentre.MasterDimmer == 180,
    "karaoke uses a steady restrained white singer spot");

CentreParLook musicCentre = CentreParDirector.Current(
    LightingCommand.Music,
    new SideWashScene(new RgbColor(120, 30, 0), new RgbColor(0, 60, 90), false));
Check(
    musicCentre.MasterDimmer == 255 &&
    musicCentre.Red == 80 && musicCentre.Green == 40 && musicCentre.Blue == 30 &&
    musicCentre.White == 0 && musicCentre.Strobe == 0 &&
    musicCentre.Program == 0 && musicCentre.ProgramSpeed == 0,
    "music uses the HYUDJ as a blended centre mood wash under direct DMX control");
Check(
    CentreParDirector.Current(
        LightingCommand.Blackout,
        new SideWashScene(new RgbColor(255, 255, 255), new RgbColor(255, 255, 255), false)) ==
        CentreParLook.Dark,
    "blackout overrides the HYUDJ scene");
byte[] blackoutFrame = RigDmxMapper.Blackout();
Check(
    blackoutFrame[7] == 0 && blackoutFrame.Skip(11).All(value => value == 0),
    "rig-wide blackout keeps all lamp and PAR channels dark");
Check(
    blackoutFrame[0] == 128 && blackoutFrame[2] == 200 && blackoutFrame[8] == 255,
    "blackout parks moving head at safe rear-centre position");

byte[] movingRig = RigDmxMapper.BuildRig(
    left,
    right,
    new MovingHeadLook(128, 200, 15, 27, 255, 36, 90, 0));
Check(
    movingRig[0] == 128 && movingRig[2] == 200,
    "moving head retains its safe base position");
Check(
    movingRig[4] == 15 && movingRig[5] == 27 && movingRig[6] == 255 && movingRig[7] == 36,
    "moving head uses clean wheel positions, steady shutter, and dimmer");
Check(
    movingRig[8] == 90 && movingRig[9] == 0 && movingRig[10] == 0,
    "programmed movement keeps fixture auto, sound, and reset disabled");

Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(220, 20, 25)) == 15, "clean red wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(20, 190, 35)) == 25, "clean green wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(30, 55, 220)) == 35, "clean blue wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(220, 180, 20)) == 45, "clean yellow wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(220, 105, 20)) == 55, "clean orange wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(20, 170, 210)) == 65, "clean light-blue wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(220, 25, 155)) == 75, "clean pink wheel centre");
Check(MovingHeadDirector.ClosestCleanColour(new RgbColor(150, 150, 150)) == 0, "open white for neutral colour");
Check(
    MovingHeadDirector.ProfileFor(LightingCommand.Music, "piano ballad") == MovingHeadMotionProfile.Drift,
    "ballad selects slow drift");
Check(
    MovingHeadDirector.ProfileFor(LightingCommand.Music, "guitar solo") == MovingHeadMotionProfile.Energy,
    "solo selects energetic motion");
SideWashScene previewIntro = RigPreview.Current(0);
SideWashScene previewFlow = RigPreview.Current(25000);
SideWashScene previewSolo = RigPreview.Current(50000);
SideWashScene previewFinale = RigPreview.Current(75000);
Check(
    !previewIntro.Finished && previewIntro.Section.Contains("intro", StringComparison.Ordinal),
    "rig preview opens with slow drift");
Check(
    MovingHeadDirector.ProfileFor(LightingCommand.Music, previewFlow.Section) == MovingHeadMotionProfile.Flow,
    "rig preview includes flowing movement");
Check(
    MovingHeadDirector.ProfileFor(LightingCommand.Music, previewSolo.Section) == MovingHeadMotionProfile.Energy,
    "rig preview includes energetic movement");
Check(previewFinale.Left != default && previewFinale.Right != default, "rig preview finale lights both PARs");
Check(RigPreview.Current(RigPreview.DurationMs).Finished, "rig preview ends after 90 seconds");

MovingHeadDirector director = new();
long directorStart = Stopwatch.GetTimestamp();
SideWashScene headGuitarScene = new(
    new RgbColor(220, 25, 150),
    new RgbColor(35, 80, 225),
    false,
    "guitar solo");
MovingHeadLook settlingLook = director.Current(
    LightingCommand.Music,
    headGuitarScene,
    directorStart,
    directorStart);
Check(
    settlingLook.AutoSoundMode == 0 && settlingLook.Dimmer == 0,
    "moving head changes clean wheels while dark");
MovingHeadLook programmedLook = director.Current(
    LightingCommand.Music,
    headGuitarScene,
    directorStart,
    directorStart + Stopwatch.Frequency);
Check(
    programmedLook.Dimmer > 0 && programmedLook.Pan != 128 && programmedLook.GoboWheel is 27 or 35 or 43 or 51,
    "programmed energetic motion relights with a clean gobo");
MovingHeadDirector pathDirector = new();
long pathStart = Stopwatch.GetTimestamp();
List<MovingHeadLook> path = [];
for (int sample = 0; sample <= 1800; sample++)
{
    path.Add(pathDirector.Current(
        LightingCommand.Music,
        headGuitarScene,
        pathStart,
        pathStart + ((Stopwatch.Frequency * sample) / 30)));
}
Check(
    path.Min(look => look.Pan) >= 88 && path.Max(look => look.Pan) <= 168 &&
    path.Max(look => look.Pan) - path.Min(look => look.Pan) >= 70,
    "programmed motion makes a wide sweep inside the calibrated pan envelope");
Check(
    path.Min(look => look.Tilt) >= 188 && path.Max(look => look.Tilt) <= 212 &&
    path.Max(look => look.Tilt) - path.Min(look => look.Tilt) >= 18,
    "programmed motion varies tilt inside the upper-wall envelope");
Check(
    path.All(look => look.AutoSoundMode == 0 && look.ColourWheel is 0 or 15 or 25 or 35 or 45 or 55 or 65 or 75),
    "programmed path never invokes fixture auto or an in-between colour value");
MovingHeadLook sectionChange = director.Current(
    LightingCommand.Music,
    new SideWashScene(
        new RgbColor(20, 170, 45),
        new RgbColor(20, 70, 160),
        false,
        "first verse"),
    directorStart,
    directorStart + (Stopwatch.Frequency * 2));
Check(sectionChange.Dimmer == 0 && sectionChange.GoboWheel == 0, "section change settles wheels while dark");
MovingHeadLook darkLook = director.Current(
    LightingCommand.Music,
    new SideWashScene(default, default, false),
    directorStart,
    directorStart + (Stopwatch.Frequency * 3));
Check(
    darkLook.AutoSoundMode == 0 && darkLook.Dimmer == 0 && darkLook.PanTiltSpeed == 255,
    "show blackout parks the head and disables program channels");

byte[] rigPacket = ArtNetPacket.Build(0, rig, 9);
Check(rigPacket[16] == 2 && rigPacket[17] == 0, "512-slot ArtDMX payload");
Check(rigPacket[29] == 11 && rigPacket[32] == 44, "rig channels in ArtDMX payload");

float[] normalizedEnergy = AudioAnalyzer.Normalize([0F, 0.1F, 0.5F, 1F]);
Check(normalizedEnergy.Length == 4, "energy normalization length");
Check(normalizedEnergy.All(value => value is >= 0F and <= 1F), "energy normalization range");

float[] beatEnergy = new float[40];
beatEnergy[10] = 0.9F;
beatEnergy[20] = 1F;
beatEnergy[30] = 0.85F;
long[] detectedBeats = AudioAnalyzer.FindBeats(beatEnergy);
Check(detectedBeats.SequenceEqual(new long[] { 500, 1000, 1500 }), "beat peak timing");

PreparedLightShow playbackShow = new(
    1,
    "test",
    "karaoke",
    new PreparedTrack("Artist", "Title", "audio.flac", "hash", 5000),
    [new RgbColor(200, 20, 10), new RgbColor(10, 20, 200)],
    new PreparedAudioAnalysis(50, Enumerable.Repeat(0.5F, 100).ToArray(), [], []));
string overrideTestRoot = Path.Combine(
    Path.GetTempPath(),
    $"karaoke-lighting-mode-override-{Guid.NewGuid():N}");
try
{
    string musicRoot = Path.Combine(overrideTestRoot, "Music");
    string karaokeRoot = Path.Combine(overrideTestRoot, "KaraokeSource");
    string showRoot = Path.Combine(overrideTestRoot, "LightShows");
    string musicPath = Path.Combine(musicRoot, "Artist", "Artist - Artist - Song.flac");
    string karaokePath = Path.Combine(karaokeRoot, "Artist", "Artist - Artist - Song.instrumental.mp3");
    LightingConfiguration overrideConfiguration = loadedConfiguration with
    {
        SourceRoots =
        [
            new MediaSourceRoot(MediaSourceMode.Music, musicRoot),
            new MediaSourceRoot(MediaSourceMode.Karaoke, karaokeRoot)
        ],
        ShowRoot = showRoot
    };
    ShowPathResolution baseResolution = ShowPathResolver.Resolve(
        musicPath,
        "Artist",
        "Song",
        overrideConfiguration.SourceRoots.Select(root => root.Path),
        showRoot)!;
    PreparedLightShow baseModeShow = playbackShow with
    {
        GeneratorVersion = "base-mode",
        Track = new PreparedTrack("Artist", "Song", "source.flac", "base-hash", 5000)
    };
    PreparedLightShow karaokeModeShow = playbackShow with
    {
        GeneratorVersion = "karaoke-mode",
        PerformanceMode = "karaoke",
        Track = new PreparedTrack("Artist", "Song", "source.instrumental.mp3", "karaoke-hash", 5000)
    };
    await ShowLibrary.SaveToPathAsync(baseModeShow, baseResolution.ShowPath);
    string karaokeOverridePath = Path.Combine(
        showRoot,
        "Karaoke",
        "Artist",
        "Artist - Song.klshow.json");
    await ShowLibrary.SaveToPathAsync(karaokeModeShow, karaokeOverridePath);

    PreparedShowLoadResult musicModeLoad = await PortableShowLibrary.LoadForTrackAsync(
        LightingOptions.Parse(["music", "Artist", "Song", musicPath], overrideConfiguration),
        overrideConfiguration);
    PreparedShowLoadResult karaokeModeLoad = await PortableShowLibrary.LoadForTrackAsync(
        LightingOptions.Parse(["karaoke", "Artist", "Song", karaokePath], overrideConfiguration),
        overrideConfiguration);
    Check(
        musicModeLoad.Show?.GeneratorVersion == "base-mode" &&
        musicModeLoad.Resolution?.ShowPath == baseResolution.ShowPath,
        "music loads the shared base show when a karaoke override exists");
    Check(
        karaokeModeLoad.Show?.GeneratorVersion == "karaoke-mode" &&
        karaokeModeLoad.Resolution?.ShowPath == karaokeOverridePath &&
        karaokeModeLoad.Reason.Contains("override", StringComparison.Ordinal),
        "karaoke prefers its mode-specific override");

    File.Delete(karaokeOverridePath);
    PreparedShowLoadResult karaokeBaseFallback = await PortableShowLibrary.LoadForTrackAsync(
        LightingOptions.Parse(["karaoke", "Artist", "Song", karaokePath], overrideConfiguration),
        overrideConfiguration);
    Check(
        karaokeBaseFallback.Show?.GeneratorVersion == "base-mode" &&
        karaokeBaseFallback.Resolution?.ShowPath == baseResolution.ShowPath,
        "karaoke falls back to the shared show when no override exists");
}
finally
{
    Directory.Delete(overrideTestRoot, true);
}
string sharedShowTestRoot = Path.Combine(
    Path.GetTempPath(),
    $"karaoke-lighting-shared-show-{Guid.NewGuid():N}");
LightingOptions sharedShowOptions = LightingOptions.Parse([
    "music",
    "Sia",
    "Towards The Sun",
    "",
    "http://jukebox:5001/server/cover?token=test&plugin=musiccenter&id=Sia%20-%20Towards%20The%20Sun"
], loadedConfiguration);
LightingOptions sharedKaraokeShowOptions = LightingOptions.Parse([
    "karaoke",
    "Sia",
    "Towards The Sun",
    "",
    "http://jukebox:5001/server/cover?token=test&plugin=karaoke&id=Sia%20-%20Towards%20The%20Sun"
], loadedConfiguration);
try
{
    string firstSharedFolder = Path.Combine(sharedShowTestRoot, "Sia");
    Directory.CreateDirectory(firstSharedFolder);
    PreparedLightShow sharedPreparedShow = playbackShow with
    {
        Track = new PreparedTrack("Sia", "Towards The Sun", "source.flac", "hash", 5000)
    };
    string firstSharedPath = Path.Combine(firstSharedFolder, "Sia - Towards The Sun.klshow.json");
    await ShowLibrary.SaveToPathAsync(sharedPreparedShow, firstSharedPath);
    LightingConfiguration sharedConfiguration = loadedConfiguration with { ShowRoot = sharedShowTestRoot };
    PreparedShowLoadResult sharedLoad = await PortableShowLibrary.LoadForTrackAsync(
        sharedShowOptions,
        sharedConfiguration);
    Check(
        sharedLoad.Show is not null && sharedLoad.Resolution?.ShowPath == firstSharedPath,
        "shared fallback loads one unique artist-title show");

    string sharedOverrideFolder = Path.Combine(sharedShowTestRoot, "Karaoke", "Sia");
    Directory.CreateDirectory(sharedOverrideFolder);
    string sharedOverridePath = Path.Combine(
        sharedOverrideFolder,
        "Sia - Towards The Sun.klshow.json");
    await ShowLibrary.SaveToPathAsync(
        sharedPreparedShow with { GeneratorVersion = "shared-karaoke-override" },
        sharedOverridePath);
    PreparedShowLoadResult sharedKaraokeLoad = await PortableShowLibrary.LoadForTrackAsync(
        sharedKaraokeShowOptions,
        sharedConfiguration);
    Check(
        sharedKaraokeLoad.Show?.GeneratorVersion == "shared-karaoke-override" &&
        sharedKaraokeLoad.Resolution?.ShowPath == sharedOverridePath,
        "shared karaoke playback prefers one unique mode override");

    string duplicateFolder = Path.Combine(sharedShowTestRoot, "Compilation");
    Directory.CreateDirectory(duplicateFolder);
    await ShowLibrary.SaveToPathAsync(
        sharedPreparedShow,
        Path.Combine(duplicateFolder, "Sia - Towards The Sun.klshow.json"));
    PreparedShowLoadResult duplicateSharedLoad = await PortableShowLibrary.LoadForTrackAsync(
        sharedShowOptions,
        sharedConfiguration);
    Check(
        duplicateSharedLoad.Show is null && duplicateSharedLoad.Reason.Contains("multiple", StringComparison.Ordinal),
        "ambiguous shared show names fall back instead of choosing the wrong show");
}
finally
{
    Directory.Delete(sharedShowTestRoot, true);
}
SideWashScene playbackScene = new PreparedShowPlayer(playbackShow, Stopwatch.GetTimestamp()).Current();
Check(!playbackScene.Finished, "prepared show starts active");
Check(playbackScene.Left != default && playbackScene.Right != default, "prepared show lights both PARs");
SideWashScene musicRuntimeScene = PreparedShowPlayer.At(playbackShow, 0, LightingCommand.Music);
SideWashScene karaokeRuntimeScene = PreparedShowPlayer.At(playbackShow, 0, LightingCommand.Karaoke);
Check(
    musicRuntimeScene.Left.Red > karaokeRuntimeScene.Left.Red,
    "runtime command applies music or karaoke brightness to one shared show");

PreparedLightShow sectionShow = playbackShow with
{
    Sections =
    [
        new PreparedLightingSection(
            0,
            5000,
            "guitar feature",
            new RgbColor(245, 16, 150),
            new RgbColor(35, 80, 255),
            1.15F)
    ]
};
SideWashScene sectionScene = new PreparedShowPlayer(sectionShow, Stopwatch.GetTimestamp()).Current();
Check(sectionScene.Section == "guitar feature", "prepared section cue is active");
Check(sectionScene.Left.Red > playbackScene.Left.Red, "section cue changes the show palette");

PreparedLightShow eventShow = playbackShow with
{
    Events =
    [
        new PreparedLightingEvent(
            0,
            "gong",
            new RgbColor(255, 188, 62),
            0,
            5000,
            1F)
    ]
};
SideWashScene eventScene = new PreparedShowPlayer(eventShow, Stopwatch.GetTimestamp()).Current();
Check(eventScene.Section == "gong", "prepared timed event is active");
Check(eventScene.Left.Red > playbackScene.Left.Red, "prepared timed event changes output colour");

PreparedLightShow strobeShow = playbackShow with
{
    Track = playbackShow.Track with { DurationMs = 25000 },
    Analysis = playbackShow.Analysis with { Energy = Enumerable.Repeat(0.5F, 500).ToArray() },
    StrobeBursts =
    [
        new PreparedStrobeBurst(1000, 12000, "disco chorus flash", 8F, 255, "disco", 255),
        new PreparedStrobeBurst(12000, 1000, "too close", 2F, 140)
    ]
};
SideWashScene strobePreparation = PreparedShowPlayer.At(strobeShow, 400, LightingCommand.Music);
SideWashScene firstStrobeFlash = PreparedShowPlayer.At(strobeShow, 1000, LightingCommand.Music);
SideWashScene activeStrobe = PreparedShowPlayer.At(strobeShow, 1300, LightingCommand.Music);
SideWashScene durationLimited = PreparedShowPlayer.At(strobeShow, 11000, LightingCommand.Music);
SideWashScene cooldownRejected = PreparedShowPlayer.At(strobeShow, 12000, LightingCommand.Music);
Check(
    strobePreparation.BackgroundStrobeActive && strobePreparation.BackgroundStrobeDimmer == 0 &&
    !strobePreparation.SingerBlackoutActive,
    "authored strobe prepares the moving head without changing the singer light");
Check(
    firstStrobeFlash.BackgroundStrobeDimmer == PreparedShowPlayer.MaximumStrobeIntensity &&
    firstStrobeFlash.BackgroundStrobeValue == PreparedShowPlayer.MaximumHardwareStrobeValue &&
    firstStrobeFlash.SingerBlackoutActive &&
    firstStrobeFlash.Section == "disco chorus flash",
    "authored strobe uses the calibrated hardware maximum and reports its cue name");
Check(
    activeStrobe.BackgroundStrobeActive &&
    activeStrobe.BackgroundStrobeDimmer == PreparedShowPlayer.MaximumStrobeIntensity &&
    activeStrobe.Left.Red < strobePreparation.Left.Red,
    "authored hardware strobe stays active while the side washes remain near black");
Check(!durationLimited.BackgroundStrobeActive, "authored strobe cannot exceed ten seconds");
Check(!cooldownRejected.BackgroundStrobeActive, "authored strobe enforces a ten-second cooldown");
CentreParLook musicDiscoHit = CentreParDirector.Current(LightingCommand.Music, firstStrobeFlash);
CentreParLook karaokeDiscoHit = CentreParDirector.Current(LightingCommand.Karaoke, firstStrobeFlash);
Check(musicDiscoHit == CentreParLook.Dark, "music strobe blacks out the singer light");
Check(karaokeDiscoHit == CentreParLook.Dark, "karaoke strobe blacks out the singer light");

MovingHeadDirector strobeDirector = new();
long strobeDirectorStart = Stopwatch.GetTimestamp();
strobeDirector.Current(
    LightingCommand.Music,
    strobePreparation,
    strobeDirectorStart,
    strobeDirectorStart);
MovingHeadLook strobeLook = strobeDirector.Current(
    LightingCommand.Music,
    firstStrobeFlash,
    strobeDirectorStart,
    strobeDirectorStart + (long)(Stopwatch.Frequency * 0.7D));
byte[] strobeFrame = RigDmxMapper.BuildRig(default, default, strobeLook);
Check(
    strobeLook.ColourWheel == 5 && strobeLook.GoboWheel == 0 &&
    strobeLook.Strobe == PreparedShowPlayer.MaximumHardwareStrobeValue &&
    strobeLook.Dimmer == PreparedShowPlayer.MaximumStrobeIntensity,
    "authored strobe uses open white, open gobo, full dimmer, and hardware strobe after preparation");
Check(
    strobeFrame[6] == PreparedShowPlayer.MaximumHardwareStrobeValue &&
    strobeFrame[7] == PreparedShowPlayer.MaximumStrobeIntensity &&
    strobeFrame[9] == 0,
    "authored strobe uses the moving-head hardware channel with auto modes disabled");

long expiredStart = Stopwatch.GetTimestamp() - (Stopwatch.Frequency * 6);
Check(new PreparedShowPlayer(playbackShow, expiredStart).Current().Finished, "prepared show ends at track duration");

long syncStart = Stopwatch.GetTimestamp();
long AtSyncMilliseconds(int milliseconds) =>
    syncStart + (long)(Stopwatch.Frequency * milliseconds / 1000D);
LiveAudioSnapshot SyncAudio(float level, int milliseconds) => new(
    true, level, level, level, 0, 0, 0, 0, 0, AtSyncMilliseconds(milliseconds));

PreparedLightShow syncShow = playbackShow with
{
    Track = playbackShow.Track with { DurationMs = 10000 },
    Analysis = new PreparedAudioAnalysis(
        100,
        Enumerable.Repeat(0.5F, 100).ToArray(),
        [],
        [])
};
PreparedShowPlayback synchronized = new(syncShow, syncStart, LightingCommand.Music);
Check(
    synchronized.Observe(SyncAudio(0.4F, 100), AtSyncMilliseconds(100)) ==
        PreparedPlaybackTransition.None,
    "prepared playback hears live output audio");
Check(
    synchronized.Observe(SyncAudio(0F, 1000), AtSyncMilliseconds(1000)) ==
        PreparedPlaybackTransition.None,
    "brief unexpected silence does not pause a prepared show");
Check(
    synchronized.Observe(SyncAudio(0F, 1900), AtSyncMilliseconds(1900)) ==
        PreparedPlaybackTransition.Paused && synchronized.IsPaused,
    "sustained unexpected silence pauses a prepared show");
long frozenElapsed = synchronized.ElapsedMilliseconds(AtSyncMilliseconds(1900));
Check(
    synchronized.ElapsedMilliseconds(AtSyncMilliseconds(5000)) == frozenElapsed,
    "prepared show clock stays frozen during a pause");
Check(
    synchronized.Observe(SyncAudio(0.4F, 5000), AtSyncMilliseconds(5000)) ==
        PreparedPlaybackTransition.None && synchronized.IsPaused,
    "audio must remain present briefly before resume");
Check(
    synchronized.Observe(SyncAudio(0.4F, 5120), AtSyncMilliseconds(5120)) ==
        PreparedPlaybackTransition.Resumed && !synchronized.IsPaused,
    "prepared show resumes when output audio returns");
Check(
    synchronized.ElapsedMilliseconds(AtSyncMilliseconds(5320)) == frozenElapsed + 200,
    "paused time is removed from the prepared show clock");

PreparedShowPlayback explicitPlayback = new(syncShow, syncStart, LightingCommand.Music);
explicitPlayback.PauseAt(3210, AtSyncMilliseconds(1000));
Check(
    explicitPlayback.IsPaused &&
    Math.Abs(explicitPlayback.ElapsedMilliseconds(AtSyncMilliseconds(5000)) - 3210) <= 1,
    "explicit pause holds the prepared show at Digital Center's position");
Check(
    explicitPlayback.Observe(SyncAudio(0.4F, 5000), AtSyncMilliseconds(5000)) ==
        PreparedPlaybackTransition.None && explicitPlayback.IsPaused,
    "live audio cannot override an explicit Digital Center pause");
explicitPlayback.ResumeAt(53205, AtSyncMilliseconds(5000));
Check(
    !explicitPlayback.IsPaused &&
    Math.Abs(explicitPlayback.ElapsedMilliseconds(AtSyncMilliseconds(5200)) - 53405) <= 1,
    "explicit resume realigns the prepared show to Digital Center's position");

PreparedShowPlayback staleCapturePause = new(syncShow, syncStart, LightingCommand.Music);
LiveAudioSnapshot lastAudibleSample = SyncAudio(0.4F, 100);
staleCapturePause.Observe(lastAudibleSample, AtSyncMilliseconds(100));
staleCapturePause.Observe(lastAudibleSample, AtSyncMilliseconds(1000));
Check(
    staleCapturePause.Observe(lastAudibleSample, AtSyncMilliseconds(1900)) ==
        PreparedPlaybackTransition.Paused,
    "stale loopback audio after heard music is treated as output silence");

float[] intentionalSilence = Enumerable.Repeat(0.5F, 100).ToArray();
Array.Fill(intentionalSilence, 0F, 15, 20);
PreparedShowPlayback naturalGap = new(
    syncShow with
    {
        Analysis = syncShow.Analysis with { Energy = intentionalSilence }
    },
    syncStart,
    LightingCommand.Music);
naturalGap.Observe(SyncAudio(0.4F, 100), AtSyncMilliseconds(100));
naturalGap.Observe(SyncAudio(0F, 1800), AtSyncMilliseconds(1800));
naturalGap.Observe(SyncAudio(0F, 2800), AtSyncMilliseconds(2800));
Check(!naturalGap.IsPaused, "an expected quiet passage does not pause a prepared show");
Check(PaletteBuilder.Secondary(new RgbColor(200, 20, 10)) != new RgbColor(200, 20, 10), "secondary palette colour");

TrackPalette amberCoverPalette = PaletteBuilder.ForTrack(
    "Chris Stapleton",
    "Tennessee Whiskey",
    new RgbColor(225, 125, 20),
    0.8);
Check(
    amberCoverPalette.Family == "amber",
    "a confident amber cover selects the amber family");
string[] variedFamilies =
[
    PaletteBuilder.ForTrack("ABBA", "Chiquitita").Family,
    PaletteBuilder.ForTrack("Queen", "Bohemian Rhapsody").Family,
    PaletteBuilder.ForTrack("Meat Loaf", "Paradise by the Dashboard Light").Family,
    PaletteBuilder.ForTrack("Chris Stapleton", "Tennessee Whiskey").Family,
    PaletteBuilder.ForTrack("The Teskey Brothers", "Crying Shame").Family
];
Check(
    variedFamilies.Distinct().Count() >= 4,
    "fallback palette rotation spreads a sample catalogue across colour families");

LiveAudioFeatureDetector kickDetector = new(48000);
kickDetector.Feed(CreateSine(48000, 60, 0.008F, 0.24F));
kickDetector.Feed(CreateSine(48000, 60, 0.55F, 0.04F));
LiveAudioSnapshot kickSnapshot = kickDetector.Current;
Check(kickSnapshot.IsActive, "live detector becomes active");
Check(kickSnapshot.KickCount > 0 && kickSnapshot.KickStrength > 0, "live detector finds a bass onset");

LiveAudioFeatureDetector transientDetector = new(48000);
transientDetector.Feed(CreateSine(48000, 5000, 0.006F, 0.24F));
transientDetector.Feed(CreateSine(48000, 5000, 0.5F, 0.04F));
LiveAudioSnapshot transientSnapshot = transientDetector.Current;
Check(transientSnapshot.TransientStrength > 0, "live detector finds a sharp transient");

long mixTime = Stopwatch.GetTimestamp();
LiveAudioSnapshot mixAudio = new(
    true, 0.7F, 0.8F, 0.4F, 1F, 0F, mixTime, 0, 1, mixTime);
SideWashScene mixedScene = LiveAudioSceneMixer.Apply(
    new SideWashScene(new RgbColor(40, 20, 10), new RgbColor(40, 20, 10), false),
    mixAudio,
    mixTime);
Check(mixedScene.Right.Red > mixedScene.Left.Red, "successive kicks alternate to the right");
Check(mixedScene.Left.Red > 40, "live kick keeps a smaller pulse on the opposite PAR");
Check(
    mixedScene.Right.Red > 200 && mixedScene.Right.Red > mixedScene.Right.Blue * 3,
    "live kick uses the red-orange accent colour");

SideWashScene restrainedScene = LiveAudioSceneMixer.Apply(
    new SideWashScene(
        new RgbColor(40, 20, 10),
        new RgbColor(40, 20, 10),
        false,
        LiveAccentScale: 0F),
    mixAudio,
    mixTime);
Check(
    restrainedScene.Left == new RgbColor(40, 20, 10) &&
    restrainedScene.Right == new RgbColor(40, 20, 10),
    "zero live accent scale preserves the prepared scene");

WaveFormat stereoFloat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
float[] interleaved = [0.25F, 0.75F, -0.5F, 0.5F];
byte[] interleavedBytes = new byte[interleaved.Length * sizeof(float)];
Buffer.BlockCopy(interleaved, 0, interleavedBytes, 0, interleavedBytes.Length);
float[] decodedMono = new float[2];
int decodedFrames = LiveAudioMonitor.DecodeMono(interleavedBytes, stereoFloat, decodedMono);
Check(decodedFrames == 2, "loopback decoder frame count");
Check(Math.Abs(decodedMono[0] - 0.5F) < 0.0001F && Math.Abs(decodedMono[1]) < 0.0001F, "loopback stereo downmix");

Check(
    ArtNetNetwork.AddressPriority(IPAddress.Parse("10.0.0.1")) <
    ArtNetNetwork.AddressPriority(IPAddress.Parse("192.168.0.1")),
    "10.x lighting interface preferred over secondary private network");

LightingOptions karaoke = LightingOptions.Parse([
    "karaoke", "ABBA", "Chiquitita", "D:\\Media\\ABBA\\ABBA - ABBA - Chiquitita.flac"
]);
Check(karaoke.Command == LightingCommand.Karaoke, "karaoke command");
Check(karaoke.Artist == "ABBA" && karaoke.Title == "Chiquitita", "karaoke artist and title order");
Check(karaoke.FilePath.EndsWith("Chiquitita.flac", StringComparison.Ordinal), "karaoke audio path");
LightingOptions digitalCenterKaraoke = LightingOptions.Parse([
    "karaoke",
    "ABBA",
    "Chiquitita",
    @"C:\KaraokeLightingExample\Karaoke\ABBA\ABBA - ABBA - Chiquitita.instrumental.mp3",
    "http://127.0.0.1:5001/plugins/karaoke/binary/cover?id=ABBA"
]);
Check(
    digitalCenterKaraoke.CoverUrl.StartsWith("http://127.0.0.1:5001/", StringComparison.Ordinal),
    "Digital Center positional cover URL");
Check(
    LightingOptions.Parse(["music", "Elton John", "Burn Down The Mission", "", "http://jukebox/cover"]).Command == LightingCommand.Blackout,
    "empty media path without valid shared metadata means blackout");
const string sharedCoverUrl =
    "http://jukebox:5001/server/cover?token=secret-token&plugin=musiccenter&id=Sia%20-%20Towards%20The%20Sun&rev=1";
LightingOptions sharedMusic = LightingOptions.Parse([
    "music", "Sia", "Towards The Sun", "", sharedCoverUrl
]);
Check(sharedMusic.Command == LightingCommand.Music, "valid Digital Center shared track is a fallback source");
Check(
    DigitalCenterSharedTrack.TryParse(sharedCoverUrl, LightingCommand.Music, out DigitalCenterSharedTrack sharedReference) &&
    sharedReference.StreamUri.AbsolutePath == "/server/stream" &&
    sharedReference.TrackId == "Sia - Towards The Sun",
    "shared cover metadata produces the matching stream identity");
Check(
    !DigitalCenterSharedTrack.TryParse(sharedCoverUrl, LightingCommand.Karaoke, out _),
    "shared library type must match the playback command");

LightingOptions noArguments = LightingOptions.Parse([]);
Check(noArguments.Command == LightingCommand.Blackout, "no arguments means blackout");
Check(noArguments.Title == "Blackout" && noArguments.Artist.Length == 0, "blackout metadata");
Check(noArguments.Host == "127.0.0.1" && noArguments.Universe == 0, "settings file supplies Art-Net endpoint");
Check(LightingOptions.Parse(["blackout"]).Command == LightingCommand.Blackout, "explicit blackout command");
Check(
    LightingOptions.Parse(["photobooth"]).Command == LightingCommand.Photobooth,
    "photobooth needs no metadata");
Check(
    LightingOptions.Parse(["photobooth", "ignored", "arguments"]).Command == LightingCommand.Photobooth,
    "photobooth ignores additional arguments");
Check(LightingOptions.Parse(["spot"]).Command == LightingCommand.Spot, "spot needs no metadata");
Check(
    LightingOptions.Parse(["spot", "ignored", "arguments"]).Command == LightingCommand.Spot,
    "spot ignores additional arguments");
Check(LightingOptions.Parse(["karaoke"]).Command == LightingCommand.Blackout, "missing karaoke metadata means blackout");
Check(
    LightingOptions.Parse(["karaoke", "ABBA", "", "track.flac"]).Command == LightingCommand.Blackout,
    "blank karaoke title means blackout");
Check(LightingOptions.Parse(["manual"]).Command == LightingCommand.Manual, "explicit manual mode");
CheckThrows<ArgumentException>(
    () => LightingOptions.Parse(["manual", "--address", "1"]),
    "legacy address override rejected");
Check(
    LightingOptions.Parse(["music", "ABBA", "Chiquitita", "https://example.test/audio.flac"]).Command == LightingCommand.Music,
    "music command");
Check(
    LightingOptions.Parse(["movie", "ABBA", "Chiquitita", "https://example.test/audio.flac"]).Command == LightingCommand.Blackout,
    "movie command means blackout");
Check(
    LightingOptions.Parse(["video", "ABBA", "Chiquitita", "https://example.test/audio.flac"]).Command == LightingCommand.Blackout,
    "video command means blackout");
Check(
    LightingOptions.Parse(["advert", "Artist", "Title", "track.flac"]).Command == LightingCommand.Blackout,
    "unknown hook command means blackout");

using Bitmap cover = new(8, 8);
using (Graphics graphics = Graphics.FromImage(cover))
{
    graphics.Clear(Color.Red);
}
RgbColor? primary = CoverPalette.FindPrimary(cover);
Check(primary is { Red: > 200, Green: < 30, Blue: < 30 }, "cover primary colour");

using Bitmap paleCover = new(20, 20);
using (Graphics graphics = Graphics.FromImage(paleCover))
{
    graphics.Clear(Color.White);
    graphics.FillRectangle(Brushes.Brown, 0, 0, 4, 10);
}
CoverPaletteAnalysis paleAnalysis = CoverPalette.Analyze(paleCover);
Check(paleAnalysis.Primary is null, "sparse cover colour uses fallback palette");

if (args.Length > 0)
{
    TrackArtwork? embedded = TrackArtworkReader.ReadEmbedded(args[0]);
    Check(embedded is { Data.Length: > 0 }, "embedded artwork from supplied track");
    if (embedded is not null)
    {
        using MemoryStream stream = new(embedded.Data);
        using Image decoded = Image.FromStream(stream);
        Check(decoded.Width > 0 && decoded.Height > 0, "embedded artwork decodes as an image");
    }
}

if (args.Length > 1)
{
    PreparedLightShow? loadedShow = await ShowLibrary.LoadForTrackAsync(args[0], args[1]);
    Check(loadedShow is not null, "prepared show loads for supplied track");
    if (loadedShow is not null)
    {
        SideWashScene loadedScene = new PreparedShowPlayer(loadedShow, Stopwatch.GetTimestamp()).Current();
        byte[] loadedFrame = RigDmxMapper.BuildSideWash(loadedScene.Left, loadedScene.Right);
        Console.WriteLine(
            $"Loaded palette: {string.Join(", ", loadedShow.Palette.Select(color => $"({color.Red},{color.Green},{color.Blue})"))}");
        Console.WriteLine(
            $"Initial DMX 12-17: {string.Join(",", loadedFrame.Skip(11).Take(6))}");

        if (loadedShow.Track.Title.Equals("Money for Nothing", StringComparison.OrdinalIgnoreCase))
        {
            Check(loadedShow.Sections.Length == 3, "Money for Nothing hand-authored cues load");
            long guitarStart = Stopwatch.GetTimestamp() - (Stopwatch.Frequency * 25);
            SideWashScene guitarScene = new PreparedShowPlayer(loadedShow, guitarStart).Current();
            Check(guitarScene.Section == "guitar entrance", "Money for Nothing guitar cue timing");
        }
        else if (loadedShow.Track.Title.Equals("Don't Lose My Number", StringComparison.OrdinalIgnoreCase))
        {
            Check(loadedShow.Sections.Length == 3, "Don't Lose My Number cues load");
            Check(loadedShow.Sections[1].SwapIntervalMs == 1200, "drum feature uses faster changes");
        }
        else if (loadedShow.Track.Title.Equals("Bohemian Rhapsody", StringComparison.OrdinalIgnoreCase))
        {
            Check(loadedShow.Sections.Length == 7, "Bohemian Rhapsody sections load");
            Check(loadedShow.Events.Length == 1, "Bohemian Rhapsody gong event loads");
            long beforeGong = Stopwatch.GetTimestamp() -
                (long)(Stopwatch.Frequency * 348.2D);
            SideWashScene gongScene = new PreparedShowPlayer(loadedShow, beforeGong).Current();
            Check(gongScene.Section == "final gong", "Bohemian Rhapsody gong timing");
        }
        else if (loadedShow.Track.Title.Equals("Paradise by the Dashboard Light", StringComparison.OrdinalIgnoreCase))
        {
            Check(loadedShow.Sections.Length == 10, "Paradise theatrical sections load");
            Check(loadedShow.Events.Length == 2, "Paradise transition events load");
            Check(
                loadedShow.Sections.Any(section => section.Name == "baseball play by play"),
                "Paradise baseball section is present");
            PreparedLightingSection? blackout = loadedShow.Sections
                .SingleOrDefault(section => section.Name == "stop right there blackout");
            Check(
                blackout is { Intensity: 0, LiveAccentScale: 0 } &&
                blackout.EndMs - blackout.StartMs == 850,
                "Paradise stop-right-there blackout is momentary and ignores live audio");
        }
        else if (loadedShow.Track.Title.Equals("Tennessee Whiskey", StringComparison.OrdinalIgnoreCase))
        {
            Check(loadedShow.Sections.Length == 8, "Tennessee Whiskey ballad sections load");
            Check(
                loadedShow.Sections.All(section => section.LiveAccentScale <= 0.58F),
                "Tennessee Whiskey uses restrained live accents");
            SideWashScene balladScene = new PreparedShowPlayer(loadedShow, Stopwatch.GetTimestamp()).Current();
            Check(balladScene.LiveAccentScale == 0.28F, "ballad scene carries live accent scale");
        }
    }
}

if (failures.Count > 0)
{
    Console.Error.WriteLine("Tests failed:");
    foreach (string failure in failures)
    {
        Console.Error.WriteLine($"- {failure}");
    }
    return 1;
}

Console.WriteLine("All protocol and argument tests passed.");
Console.WriteLine($"Configured Art-Net host: {noArguments.Host}");
return 0;

void Check(bool condition, string name)
{
    if (!condition)
    {
        failures.Add(name);
    }
}

void CheckThrows<TException>(Action action, string name) where TException : Exception
{
    try
    {
        action();
        failures.Add(name);
    }
    catch (TException)
    {
    }
}

float[] CreateSine(int sampleRate, float frequency, float amplitude, float seconds)
{
    int count = (int)(sampleRate * seconds);
    float[] samples = new float[count];
    for (int index = 0; index < count; index++)
    {
        samples[index] = amplitude * MathF.Sin(2F * MathF.PI * frequency * index / sampleRate);
    }
    return samples;
}

bool IsPhotoboothFrame(byte[] frame)
{
    return frame[4] == 0 &&
        frame[5] == 0 &&
        frame[7] == 255 &&
        frame[9] == 0 &&
        frame[11] == 255 && frame[12] == 255 && frame[13] == 255 &&
        frame[14] == 255 && frame[15] == 255 && frame[16] == 255 &&
        frame[17] == 255 && frame[18] == 0 && frame[19] == 0 && frame[20] == 0 &&
        frame[21] == 255 && frame[22] == 0 && frame[23] == 0 && frame[24] == 0;
}

bool IsSpotFrame(byte[] frame)
{
    return frame.Take(11).SequenceEqual(new byte[] { 40, 0, 255, 0, 5, 0, 255, 255, 80, 0, 0 }) &&
        frame.Skip(11).All(value => value == 0);
}

bool IsBlackoutFrame(byte[] frame)
{
    return frame[7] == 0 && frame.Skip(11).All(value => value == 0);
}

internal sealed class RecordingDmxTransport : IDmxTransport
{
    private readonly object sync = new();
    private readonly List<byte[]> frames = [];

    public string Description => "recording transport";
    public long FramesSent { get; private set; }
    public string State => "active";

    public void Send(ReadOnlySpan<byte> dmxSlots)
    {
        lock (sync)
        {
            frames.Add(dmxSlots.ToArray());
            FramesSent++;
        }
    }

    public bool ContainsFrame(Func<byte[], bool> predicate)
    {
        lock (sync)
        {
            return frames.Any(predicate);
        }
    }

    public bool ContainsFrameAfter(Func<byte[], bool> first, Func<byte[], bool> second)
    {
        lock (sync)
        {
            int firstIndex = frames.FindIndex(frame => first(frame));
            return firstIndex >= 0 && frames.Skip(firstIndex + 1).Any(second);
        }
    }

    public bool LatestMatches(Func<byte[], bool> predicate)
    {
        lock (sync)
        {
            return frames.Count > 0 && predicate(frames[^1]);
        }
    }

    public string Describe()
    {
        lock (sync)
        {
            return $"Recorded {frames.Count} frames. " + string.Join(
                " | ",
                frames
                    .Select(frame =>
                        $"head={frame[7]}, left={frame[11]}/{frame[12]}/{frame[13]}, right={frame[14]}/{frame[15]}/{frame[16]}")
                    .Distinct());
        }
    }

    public void Dispose()
    {
    }
}
