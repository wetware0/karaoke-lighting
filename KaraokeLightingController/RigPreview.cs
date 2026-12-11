namespace KaraokeLightingController;

public static class RigPreview
{
    public const long DurationMs = 90000;

    public static SideWashScene Current(long elapsedMs)
    {
        if (elapsedMs < 0 || elapsedMs >= DurationMs)
        {
            return new SideWashScene(default, default, true);
        }

        PreviewSection section = elapsedMs switch
        {
            < 20000 => new PreviewSection(
                "preview intro drift",
                new RgbColor(24, 48, 190),
                new RgbColor(10, 165, 190),
                0.54F,
                7000),
            < 43000 => new PreviewSection(
                "preview colour flow",
                new RgbColor(215, 22, 145),
                new RgbColor(35, 78, 230),
                0.66F,
                4600),
            < 68000 => new PreviewSection(
                "preview guitar solo",
                new RgbColor(245, 95, 18),
                new RgbColor(225, 25, 125),
                0.78F,
                2100),
            _ => new PreviewSection(
                "preview finale",
                new RgbColor(24, 195, 65),
                new RgbColor(235, 185, 18),
                0.70F,
                3200)
        };

        double pulse = 0.82D + (0.18D * ((Math.Sin(elapsedMs * Math.PI / 1800D) + 1D) / 2D));
        float level = (float)(section.Level * pulse);
        bool swap = (elapsedMs / section.SwapIntervalMs) % 2 == 1;
        RgbColor left = Scale(swap ? section.Secondary : section.Primary, level);
        RgbColor right = Scale(swap ? section.Primary : section.Secondary, level);
        return new SideWashScene(left, right, false, section.Name, 0F);
    }

    private static RgbColor Scale(RgbColor colour, float level)
    {
        return new RgbColor(
            (byte)Math.Clamp((int)Math.Round(colour.Red * level), 0, 255),
            (byte)Math.Clamp((int)Math.Round(colour.Green * level), 0, 255),
            (byte)Math.Clamp((int)Math.Round(colour.Blue * level), 0, 255));
    }

    private readonly record struct PreviewSection(
        string Name,
        RgbColor Primary,
        RgbColor Secondary,
        float Level,
        int SwapIntervalMs);
}
