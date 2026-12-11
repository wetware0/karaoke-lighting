namespace KaraokeLightingController;

public static class CentreParDirector
{
    public static CentreParLook Current(LightingCommand command, SideWashScene scene)
    {
        if (scene.SingerBlackoutActive)
        {
            return CentreParLook.Dark;
        }

        return command switch
        {
            LightingCommand.Photobooth => CentreParLook.PhotoboothWhite,
            LightingCommand.Karaoke => CentreParLook.KaraokeSpot,
            LightingCommand.Music when !scene.Finished => MusicMood(scene),
            _ => CentreParLook.Dark
        };
    }

    private static CentreParLook MusicMood(SideWashScene scene)
    {
        return MusicMood(new RgbColor(
            Blend(scene.Left.Red, scene.Right.Red),
            Blend(scene.Left.Green, scene.Right.Green),
            Blend(scene.Left.Blue, scene.Right.Blue)));
    }

    private static CentreParLook MusicMood(RgbColor colour)
    {
        if (colour == default)
        {
            return CentreParLook.Dark;
        }

        return new CentreParLook(
            255,
            colour.Red,
            colour.Green,
            colour.Blue,
            0,
            0,
            0,
            0);
    }

    private static byte Blend(byte primary, byte secondary)
    {
        return (byte)(((primary * 2) + secondary) / 3);
    }
}
