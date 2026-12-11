using System.Drawing.Drawing2D;
using KaraokeLightingController;

namespace KaraokeLightingStudio;

public sealed class StageView : Control
{
    private static readonly Font CaptionFont = new("Segoe UI", 9F);
    private static readonly Font StatusFont = new("Segoe UI", 9F);

    private StudioFixtureState? state;

    public StageView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(12, 14, 18);
        ForeColor = Color.Gainsboro;
        MinimumSize = new Size(480, 300);
    }

    public StudioFixtureState? State
    {
        get => state;
        set
        {
            state = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle room = new(24, 24, Math.Max(1, Width - 48), Math.Max(1, Height - 48));

        using LinearGradientBrush background = new(
            room,
            Color.FromArgb(28, 32, 40),
            Color.FromArgb(9, 11, 15),
            LinearGradientMode.Vertical);
        e.Graphics.FillRectangle(background, room);

        using Pen roomBorder = new(Color.FromArgb(62, 69, 80));
        e.Graphics.DrawRectangle(roomBorder, room);
        DrawStage(e.Graphics, room);

        if (state is null)
        {
            using Brush message = new SolidBrush(Color.FromArgb(145, 152, 165));
            e.Graphics.DrawString(
                "The virtual stage will appear here",
                Font,
                message,
                room.Left + 18,
                room.Top + 18);
            return;
        }

        DrawMovingHead(e.Graphics, room, state.MovingHead);
        DrawWash(e.Graphics, room, state.Left, true, "Left PAR");
        DrawWash(e.Graphics, room, state.Right, false, "Right PAR");
        DrawCentre(e.Graphics, room);
        DrawStatus(e.Graphics, room, state);
    }

    private static void DrawStage(Graphics graphics, Rectangle room)
    {
        int stageTop = room.Top + (int)(room.Height * 0.63F);
        Rectangle stage = new(room.Left + 55, stageTop, room.Width - 110, room.Bottom - stageTop - 28);
        using Brush stageFill = new SolidBrush(Color.FromArgb(34, 35, 40));
        using Pen stageEdge = new(Color.FromArgb(78, 80, 88));
        graphics.FillRectangle(stageFill, stage);
        graphics.DrawRectangle(stageEdge, stage);
        using Brush label = new SolidBrush(Color.FromArgb(125, 132, 145));
        graphics.DrawString("STAGE", CaptionFont, label, stage.Left + 8, stage.Bottom - 21);
    }

    private static void DrawWash(
        Graphics graphics,
        Rectangle room,
        RgbColor rgb,
        bool leftSide,
        string name)
    {
        int fixtureX = leftSide ? room.Left + 75 : room.Right - 75;
        int fixtureY = room.Bottom - 64;
        int targetX = leftSide ? room.Left + (room.Width * 2 / 5) : room.Left + (room.Width * 3 / 5);
        int targetY = room.Top + room.Height / 3;
        Color colour = rgb.ToDrawingColor();

        Point[] beam =
        [
            new Point(fixtureX - 8, fixtureY - 4),
            new Point(fixtureX + 8, fixtureY - 4),
            new Point(targetX + (leftSide ? 80 : -80), targetY),
            new Point(targetX + (leftSide ? -20 : 20), targetY)
        ];
        using Brush beamFill = new SolidBrush(Color.FromArgb(58, colour));
        graphics.FillPolygon(beamFill, beam);

        Rectangle glow = new(targetX - 55, targetY - 38, 110, 76);
        using Brush glowFill = new SolidBrush(Color.FromArgb(125, colour));
        graphics.FillEllipse(glowFill, glow);

        using Brush fixture = new SolidBrush(Color.FromArgb(58, 62, 70));
        graphics.FillEllipse(fixture, fixtureX - 18, fixtureY - 14, 36, 28);
        using Brush lamp = new SolidBrush(colour);
        graphics.FillEllipse(lamp, fixtureX - 10, fixtureY - 9, 20, 18);
        using Brush text = new SolidBrush(Color.Gainsboro);
        SizeF textSize = graphics.MeasureString(name, CaptionFont);
        graphics.DrawString(name, CaptionFont, text, fixtureX - (textSize.Width / 2), fixtureY + 18);
    }

    private static void DrawMovingHead(Graphics graphics, Rectangle room, MovingHeadLook head)
    {
        int fixtureX = room.Left + room.Width / 2;
        int fixtureY = room.Top + 38;
        float pan = (head.Pan - 128) / 80F;
        float tilt = (head.Tilt - 200) / 45F;
        int targetX = fixtureX + (int)(pan * room.Width * 0.42F);
        int targetY = room.Top + (int)(room.Height * (0.42F + (tilt * 0.15F)));
        Color colour = MovingHeadColour(head.ColourWheel);

        if (head.Dimmer > 0)
        {
            int alpha = Math.Clamp(30 + head.Dimmer, 30, 170);
            Point[] beam =
            [
                new Point(fixtureX - 6, fixtureY + 8),
                new Point(fixtureX + 6, fixtureY + 8),
                new Point(targetX + 32, targetY + 32),
                new Point(targetX - 32, targetY + 32)
            ];
            using Brush beamFill = new SolidBrush(Color.FromArgb(alpha, colour));
            graphics.FillPolygon(beamFill, beam);
            using Brush pool = new SolidBrush(Color.FromArgb(Math.Min(210, alpha + 40), colour));
            graphics.FillEllipse(pool, targetX - 38, targetY + 12, 76, 40);
        }

        using Brush yoke = new SolidBrush(Color.FromArgb(80, 85, 95));
        graphics.FillRectangle(yoke, fixtureX - 24, fixtureY - 12, 48, 28);
        using Brush lens = new SolidBrush(head.Dimmer > 0 ? colour : Color.FromArgb(25, 27, 31));
        graphics.FillEllipse(lens, fixtureX - 14, fixtureY - 9, 28, 22);
        using Brush text = new SolidBrush(Color.Gainsboro);
        graphics.DrawString("Moving head", CaptionFont, text, fixtureX - 43, fixtureY + 20);
    }

    private static void DrawCentre(Graphics graphics, Rectangle room)
    {
        int x = room.Left + room.Width / 2;
        int y = room.Bottom - 64;
        using Pen outline = new(Color.FromArgb(86, 91, 102), 2F);
        graphics.DrawEllipse(outline, x - 16, y - 12, 32, 24);
        using Brush text = new SolidBrush(Color.FromArgb(120, 126, 138));
        graphics.DrawString("Centre awaiting profile", CaptionFont, text, x - 65, y + 18);
    }

    private static void DrawStatus(Graphics graphics, Rectangle room, StudioFixtureState fixtureState)
    {
        string section = string.IsNullOrWhiteSpace(fixtureState.Section) ? "Generated show" : fixtureState.Section;
        string values =
            $"{section}   |   Head P {fixtureState.MovingHead.Pan}  T {fixtureState.MovingHead.Tilt}  " +
            $"Colour {fixtureState.MovingHead.ColourWheel}  Gobo {fixtureState.MovingHead.GoboWheel}  " +
            $"Dimmer {fixtureState.MovingHead.Dimmer}";
        using Brush text = new SolidBrush(Color.FromArgb(195, 202, 214));
        graphics.DrawString(values, StatusFont, text, room.Left + 12, room.Top + 8);
    }

    private static Color MovingHeadColour(byte wheel)
    {
        return wheel switch
        {
            15 => Color.FromArgb(235, 35, 40),
            25 => Color.FromArgb(35, 215, 65),
            35 => Color.FromArgb(40, 70, 235),
            45 => Color.FromArgb(245, 215, 35),
            55 => Color.FromArgb(245, 120, 30),
            65 => Color.FromArgb(45, 205, 225),
            75 => Color.FromArgb(235, 45, 165),
            _ => Color.White
        };
    }
}
