using System.Drawing;

namespace KaraokeLightingController;

public readonly record struct RgbColor(byte Red, byte Green, byte Blue)
{
    public Color ToDrawingColor() => Color.FromArgb(Red, Green, Blue);
}
