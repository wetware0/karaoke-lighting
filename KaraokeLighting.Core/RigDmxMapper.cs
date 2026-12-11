namespace KaraokeLightingController;

public static class RigDmxMapper
{
    public const int DmxSlotCount = 512;
    public const int MovingHeadStartAddress = 1;
    public const int LeftParStartAddress = 12;
    public const int RightParStartAddress = 15;
    public const int SpotStartAddress = 18;

    public static byte[] BuildSideWash(RgbColor left, RgbColor right)
    {
        return BuildRig(left, right, MovingHeadLook.DarkCentre);
    }

    public static byte[] BuildRig(RgbColor left, RgbColor right, MovingHeadLook movingHead)
    {
        return BuildRig(left, right, CentreParLook.Dark, movingHead);
    }

    public static byte[] BuildRig(
        RgbColor left,
        RgbColor right,
        CentreParLook centre,
        MovingHeadLook movingHead)
    {
        byte[] slots = Blackout();
        WriteRgb(slots, LeftParStartAddress, left);
        WriteRgb(slots, RightParStartAddress, right);
        WriteCentrePar(slots, centre);
        WriteMovingHead(slots, movingHead);
        return slots;
    }

    public static byte[] Blackout()
    {
        byte[] slots = new byte[DmxSlotCount];
        WriteMovingHead(slots, MovingHeadLook.DarkCentre);
        return slots;
    }

    private static void WriteMovingHead(byte[] slots, MovingHeadLook look)
    {
        int offset = MovingHeadStartAddress - 1;
        slots[offset] = look.Pan;
        slots[offset + 1] = 0;
        slots[offset + 2] = look.Tilt;
        slots[offset + 3] = 0;
        slots[offset + 4] = look.ColourWheel;
        slots[offset + 5] = look.GoboWheel;
        slots[offset + 6] = look.Strobe;
        slots[offset + 7] = look.Dimmer;
        slots[offset + 8] = look.PanTiltSpeed;
        slots[offset + 9] = look.AutoSoundMode;
        slots[offset + 10] = 0;
    }

    private static void WriteRgb(byte[] slots, int startAddress, RgbColor color)
    {
        int offset = startAddress - 1;
        slots[offset] = color.Red;
        slots[offset + 1] = color.Green;
        slots[offset + 2] = color.Blue;
    }

    private static void WriteCentrePar(byte[] slots, CentreParLook look)
    {
        int offset = SpotStartAddress - 1;
        slots[offset] = look.MasterDimmer;
        slots[offset + 1] = look.Red;
        slots[offset + 2] = look.Green;
        slots[offset + 3] = look.Blue;
        slots[offset + 4] = look.White;
        slots[offset + 5] = look.Strobe;
        slots[offset + 6] = look.Program;
        slots[offset + 7] = look.ProgramSpeed;
    }
}

public readonly record struct CentreParLook(
    byte MasterDimmer,
    byte Red,
    byte Green,
    byte Blue,
    byte White,
    byte Strobe,
    byte Program,
    byte ProgramSpeed)
{
    public static CentreParLook Dark => default;
    public static CentreParLook PhotoboothWhite => new(255, 0, 0, 0, 255, 0, 0, 0);
    public static CentreParLook KaraokeSpot => new(180, 0, 0, 0, 255, 0, 0, 0);
}

public readonly record struct MovingHeadLook(
    byte Pan,
    byte Tilt,
    byte ColourWheel,
    byte GoboWheel,
    byte Strobe,
    byte Dimmer,
    byte PanTiltSpeed,
    byte AutoSoundMode)
{
    public static MovingHeadLook DarkCentre => new(128, 200, 0, 0, 0, 0, 255, 0);
    public static MovingHeadLook PhotoboothWhite => new(128, 200, 0, 0, 255, 255, 255, 0);
    public static MovingHeadLook Spot(byte pan, byte tilt, byte movementSpeed) =>
        new(pan, tilt, 5, 0, 255, 255, movementSpeed, 0);
}
