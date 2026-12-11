using System.Diagnostics;
using KaraokeLightingController;

if (args.Length < 2 || !int.TryParse(args[1], out int requestedMovingValue))
{
    Console.Error.WriteLine("Usage: KaraokeLightingDmxTest moving|singer <strobe-value> [duration-ms] [brightness]");
    Console.Error.WriteLine("       KaraokeLightingDmxTest both <moving-value> <singer-value> [duration-ms] [moving-delay-ms] [brightness]");
    return 2;
}

string target = args[0].Trim().ToLowerInvariant();
if (target is not ("moving" or "singer" or "both"))
{
    Console.Error.WriteLine("Target must be moving, singer, or both.");
    return 2;
}

int durationIndex = target == "both" ? 3 : 2;
if (target == "both" && (args.Length < 3 || !int.TryParse(args[2], out _)))
{
    Console.Error.WriteLine("Both requires separate moving-head and singer-light strobe values.");
    return 2;
}

int durationMs = args.Length > durationIndex && int.TryParse(args[durationIndex], out int requestedDuration)
    ? Math.Clamp(requestedDuration, 250, 5000)
    : 3000;
int movingDelayMs = target == "both" && args.Length >= 5 && int.TryParse(args[4], out int requestedDelay)
    ? Math.Clamp(requestedDelay, 0, 500)
    : 0;
int brightnessIndex = target == "both" ? 5 : 3;
byte brightness = args.Length > brightnessIndex && int.TryParse(args[brightnessIndex], out int requestedBrightness)
    ? (byte)Math.Clamp(requestedBrightness, 1, 255)
    : (byte)180;
byte movingStrobeValue = (byte)Math.Clamp(requestedMovingValue, 0, 255);
byte singerStrobeValue = target == "both"
    ? (byte)Math.Clamp(int.Parse(args[2]), 0, 255)
    : movingStrobeValue;
LightingConfiguration configuration = LightingConfiguration.Load();

using IDmxTransport output = DmxTransportFactory.Create(configuration);
if (target is "moving" or "both")
{
    byte[] preparation = RigDmxMapper.Blackout();
    preparation[0] = 40;
    preparation[1] = 0;
    preparation[2] = 255;
    preparation[3] = 0;
    preparation[4] = 5;
    preparation[5] = 0;
    preparation[6] = 255;
    preparation[7] = 0;
    preparation[8] = 80;
    preparation[9] = 0;
    preparation[10] = 0;

    Console.WriteLine("Moving the head into position in darkness for three seconds.");
    long preparationStartedAt = Stopwatch.GetTimestamp();
    while (Stopwatch.GetElapsedTime(preparationStartedAt).TotalMilliseconds < 3000)
    {
        output.Send(preparation);
        Thread.Sleep(50);
    }
}

byte[] frame = RigDmxMapper.Blackout();
if (target is "moving" or "both")
{
    frame[0] = 40;
    frame[1] = 0;
    frame[2] = 255;
    frame[3] = 0;
    frame[4] = 5;
    frame[5] = 0;
    frame[6] = movingStrobeValue;
    frame[7] = brightness;
    frame[8] = 80;
    frame[9] = 0;
    frame[10] = 0;
}
if (target is "singer" or "both")
{
    frame[17] = brightness;
    frame[18] = 0;
    frame[19] = 0;
    frame[20] = 0;
    frame[21] = 255;
    frame[22] = singerStrobeValue;
    frame[23] = 0;
    frame[24] = 0;
}

Console.WriteLine(
    $"Testing {target} hardware strobe at moving DMX {movingStrobeValue}, singer DMX {singerStrobeValue} " +
    $"at brightness {brightness} for {durationMs} ms with a {movingDelayMs} ms moving-head delay " +
    $"through {output.Description}.");
byte[] startupFrame = (byte[])frame.Clone();
if (movingDelayMs > 0)
{
    startupFrame[6] = 255;
    startupFrame[7] = 0;
}
long startedAt = Stopwatch.GetTimestamp();
while (Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds < durationMs)
{
    bool movingHeadDelayed = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds < movingDelayMs;
    output.Send(movingHeadDelayed ? startupFrame : frame);
    Thread.Sleep(10);
}

byte[] blackout = RigDmxMapper.Blackout();
for (int count = 0; count < 10; count++)
{
    output.Send(blackout);
    Thread.Sleep(50);
}

Console.WriteLine("Blackout sent.");
return 0;
