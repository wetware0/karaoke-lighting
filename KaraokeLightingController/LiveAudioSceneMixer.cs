namespace KaraokeLightingController;

public static class LiveAudioSceneMixer
{
    private static readonly RgbColor KickAccent = new(255, 38, 8);

    public static SideWashScene Apply(SideWashScene scene, LiveAudioSnapshot audio, long now)
    {
        if (scene.Finished || !audio.IsFresh(now))
        {
            return scene;
        }

        float response = Math.Clamp(scene.LiveAccentScale, 0F, 2F);
        float kick = Math.Clamp(audio.KickPulse(now) * response, 0F, 1F);
        float transient = Math.Clamp(audio.TransientPulse(now) * response, 0F, 1F);
        float ambientLift = Math.Clamp((audio.Level - 0.35F) * 0.16F * response, 0F, 0.08F);

        RgbColor left = Brighten(scene.Left, ambientLift);
        RgbColor right = Brighten(scene.Right, ambientLift);

        if (transient > 0)
        {
            float whiteMix = transient * 0.38F;
            left = Mix(left, new RgbColor(255, 255, 255), whiteMix);
            right = Mix(right, new RgbColor(255, 255, 255), whiteMix);
        }

        if (kick > 0)
        {
            float accentMix = 0.40F + (kick * 0.52F);
            float softBoost = kick * 0.20F;
            if ((audio.KickCount & 1) == 0)
            {
                left = Mix(left, KickAccent, accentMix);
                right = Brighten(right, softBoost);
            }
            else
            {
                left = Brighten(left, softBoost);
                right = Mix(right, KickAccent, accentMix);
            }
        }

        return new SideWashScene(
            left,
            right,
            false,
            scene.Section,
            scene.LiveAccentScale,
            scene.BackgroundStrobeActive,
            scene.BackgroundStrobeDimmer,
            scene.BackgroundStrobeValue,
            scene.SingerBlackoutActive);
    }

    private static RgbColor Brighten(RgbColor color, float amount)
    {
        float multiplier = 1F + Math.Max(0, amount);
        return new RgbColor(
            Clamp(color.Red * multiplier),
            Clamp(color.Green * multiplier),
            Clamp(color.Blue * multiplier));
    }

    private static RgbColor Mix(RgbColor color, RgbColor target, float amount)
    {
        float mix = Math.Clamp(amount, 0F, 1F);
        return new RgbColor(
            Clamp(color.Red + ((target.Red - color.Red) * mix)),
            Clamp(color.Green + ((target.Green - color.Green) * mix)),
            Clamp(color.Blue + ((target.Blue - color.Blue) * mix)));
    }

    private static byte Clamp(float value)
    {
        return (byte)Math.Clamp((int)Math.Round(value), 0, 255);
    }
}
