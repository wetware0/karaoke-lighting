using System.Text.Json;
using KaraokeLightingController;
using KaraokeLightingStudio;

List<string> failures = [];
string testFolder = Path.Combine(Path.GetTempPath(), $"karaoke-lighting-studio-{Guid.NewGuid():N}");

try
{
    PreparedLightShow sourceShow = new(
        ShowLibrary.CurrentShowSchemaVersion,
        "studio-test",
        "music",
        new PreparedTrack("Test Artist", "Test Title", "test.flac", "studio-test-hash", 4000),
        [new RgbColor(220, 30, 20), new RgbColor(20, 60, 220)],
        new PreparedAudioAnalysis(
            100,
            [0.1F, 0.2F, 0.6F, 0.8F, 0.4F, 0.3F, 0.7F, 0.5F, 0.2F, 0.1F],
            [200, 600],
            [200]));

    string showPath = await ShowLibrary.SaveAsync(sourceShow, testFolder);
    string cuePath = ShowLibrary.CuePathForShow(showPath);
    PreparedCueFile cues = new(
        ShowLibrary.CurrentCueSchemaVersion,
        [
            new PreparedLightingSection(
                500,
                1500,
                "test section",
                new RgbColor(10, 200, 60),
                new RgbColor(180, 20, 190),
                0.9F,
                800,
                0.5F)
        ])
    {
        Events =
        [
            new PreparedLightingEvent(900, "test hit", new RgbColor(255, 180, 50), 50, 200, 1F)
        ],
        StrobeBursts =
        [
            new PreparedStrobeBurst(1000, 750, "test strobe", 2F, 120)
        ]
    };
    Directory.CreateDirectory(testFolder);
    await File.WriteAllTextAsync(
        cuePath,
        JsonSerializer.Serialize(cues, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        }));

    StudioShowDocument document = await StudioShowDocument.LoadAsync(showPath);
    Check(document.HasCueFile, "Studio detects the companion cue file");
    Check(document.Show.Sections.Length == 1, "Studio overlays hand-authored sections");
    Check(document.Show.Events.Length == 1, "Studio overlays hand-authored events");
    Check(document.Show.StrobeBursts.Length == 1, "Studio overlays hand-authored strobe bursts");
    Check(document.Show.Track.Title == "Test Title", "Studio loads show metadata");

    StudioPlaybackModel playback = new(document.Show);
    StudioFixtureState fixtureState = playback.At(750);
    SideWashScene controllerScene = PreparedShowPlayer.At(document.Show, 750);
    Check(fixtureState.Left == controllerScene.Left, "Studio left PAR matches the shared renderer");
    Check(fixtureState.Right == controllerScene.Right, "Studio right PAR matches the shared renderer");
    Check(fixtureState.Section == controllerScene.Section, "Studio section matches the shared renderer");
    Check(fixtureState.DmxSlots.Length == RigDmxMapper.DmxSlotCount, "Studio produces a complete fixture-state frame");
    Check(
        fixtureState.DmxSlots[RigDmxMapper.LeftParStartAddress - 1] == fixtureState.Left.Red &&
        fixtureState.DmxSlots[RigDmxMapper.RightParStartAddress - 1] == fixtureState.Right.Red,
        "Studio fixture state uses the shared DMX mapper");

    StudioFixtureState firstPass = playback.At(1200);
    playback.At(2500);
    StudioFixtureState secondPass = playback.At(1200);
    Check(firstPass.Left == secondPass.Left && firstPass.Right == secondPass.Right, "Seeking is deterministic");
    Check(firstPass.MovingHead == secondPass.MovingHead, "Moving-head preview resets deterministically after seeking");

    CheckThrows<ArgumentException>(
        () => ShowLibrary.CuePathForShow(Path.Combine(testFolder, "wrong.json")),
        "Studio rejects non-show filenames");

    PreparedLightShow futureShow = sourceShow with { SchemaVersion = 99 };
    string futurePath = Path.Combine(testFolder, "future.klshow.json");
    await File.WriteAllTextAsync(
        futurePath,
        JsonSerializer.Serialize(futureShow, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    Check(await ShowLibrary.LoadAsync(futurePath) is null, "Studio rejects unknown show schema versions");
}
finally
{
    if (Directory.Exists(testFolder))
    {
        Directory.Delete(testFolder, true);
    }
}

if (failures.Count > 0)
{
    Console.Error.WriteLine("Studio tests failed:");
    foreach (string failure in failures)
    {
        Console.Error.WriteLine($"- {failure}");
    }
    return 1;
}

Console.WriteLine("All Lighting Studio foundation tests passed.");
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
