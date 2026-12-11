using System.Drawing.Drawing2D;
using KaraokeLightingController;

namespace KaraokeLightingStudio;

public sealed class TimelineView : Control
{
    private const int LeftMargin = 14;
    private const int RightMargin = 14;
    private const int TopMargin = 14;
    private const int SectionHeight = 30;

    private PreparedLightShow? show;
    private long positionMs;

    public TimelineView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(20, 23, 28);
        ForeColor = Color.Gainsboro;
        Cursor = Cursors.Hand;
        MinimumSize = new Size(320, 150);
    }

    public event EventHandler<long>? SeekRequested;

    public PreparedLightShow? LightShow
    {
        get => show;
        set
        {
            show = value;
            positionMs = 0;
            Invalidate();
        }
    }

    public long PositionMs
    {
        get => positionMs;
        set
        {
            positionMs = value;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (show is null || show.Track.DurationMs <= 0)
        {
            return;
        }

        Rectangle plot = PlotRectangle();
        double fraction = Math.Clamp((e.X - plot.Left) / (double)Math.Max(1, plot.Width), 0D, 1D);
        SeekRequested?.Invoke(this, (long)Math.Round(show.Track.DurationMs * fraction));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle plot = PlotRectangle();
        using Pen border = new(Color.FromArgb(64, 70, 80));
        e.Graphics.DrawRectangle(border, plot);

        if (show is null)
        {
            using Brush emptyText = new SolidBrush(Color.FromArgb(145, 152, 165));
            e.Graphics.DrawString(
                "Open a .klshow.json file to view its timeline",
                Font,
                emptyText,
                new PointF(plot.Left + 12, plot.Top + 12));
            return;
        }

        DrawSections(e.Graphics, plot, show);
        DrawEnergy(e.Graphics, plot, show.Analysis.Energy);
        DrawMarkers(e.Graphics, plot, show);
        DrawPlayhead(e.Graphics, plot, show.Track.DurationMs);
    }

    private void DrawSections(Graphics graphics, Rectangle plot, PreparedLightShow lightShow)
    {
        int top = plot.Bottom - SectionHeight;
        using Brush empty = new SolidBrush(Color.FromArgb(28, 31, 37));
        graphics.FillRectangle(empty, plot.Left, top, plot.Width, SectionHeight);

        foreach (PreparedLightingSection section in lightShow.Sections)
        {
            int left = TimeToX(section.StartMs, plot, lightShow.Track.DurationMs);
            int right = TimeToX(section.EndMs, plot, lightShow.Track.DurationMs);
            Color colour = section.Primary.ToDrawingColor();
            using Brush fill = new SolidBrush(Color.FromArgb(135, colour));
            graphics.FillRectangle(fill, left, top, Math.Max(1, right - left), SectionHeight);
        }

        using Pen divider = new(Color.FromArgb(75, 82, 94));
        graphics.DrawLine(divider, plot.Left, top, plot.Right, top);
    }

    private static void DrawEnergy(Graphics graphics, Rectangle plot, float[] energy)
    {
        if (energy.Length == 0 || plot.Width < 2)
        {
            return;
        }

        int bottom = plot.Bottom - SectionHeight - 2;
        int availableHeight = Math.Max(1, bottom - plot.Top - 3);
        PointF[] points = new PointF[plot.Width];
        for (int pixel = 0; pixel < plot.Width; pixel++)
        {
            int start = pixel * energy.Length / plot.Width;
            int end = Math.Max(start + 1, (pixel + 1) * energy.Length / plot.Width);
            end = Math.Min(end, energy.Length);
            float level = 0;
            for (int index = start; index < end; index++)
            {
                level = Math.Max(level, energy[index]);
            }

            points[pixel] = new PointF(
                plot.Left + pixel,
                bottom - (Math.Clamp(level, 0F, 1F) * availableHeight));
        }

        using Pen energyPen = new(Color.FromArgb(75, 205, 224), 1.5F);
        graphics.DrawLines(energyPen, points);
    }

    private static void DrawMarkers(Graphics graphics, Rectangle plot, PreparedLightShow lightShow)
    {
        int markerBottom = plot.Bottom - SectionHeight;
        using Pen beatPen = new(Color.FromArgb(50, 255, 255, 255));
        foreach (long beat in lightShow.Analysis.BeatsMs)
        {
            int x = TimeToX(beat, plot, lightShow.Track.DurationMs);
            graphics.DrawLine(beatPen, x, plot.Top, x, markerBottom);
        }

        using Pen downbeatPen = new(Color.FromArgb(135, 255, 255, 255), 1.5F);
        foreach (long downbeat in lightShow.Analysis.DownbeatsMs)
        {
            int x = TimeToX(downbeat, plot, lightShow.Track.DurationMs);
            graphics.DrawLine(downbeatPen, x, plot.Top, x, markerBottom);
        }

        using Pen eventPen = new(Color.FromArgb(255, 185, 72), 2F);
        foreach (PreparedLightingEvent lightingEvent in lightShow.Events)
        {
            int x = TimeToX(lightingEvent.AtMs, plot, lightShow.Track.DurationMs);
            graphics.DrawLine(eventPen, x, plot.Top, x, plot.Bottom);
        }
    }

    private void DrawPlayhead(Graphics graphics, Rectangle plot, long durationMs)
    {
        int x = TimeToX(positionMs, plot, durationMs);
        using Pen playhead = new(Color.White, 2F);
        graphics.DrawLine(playhead, x, plot.Top, x, plot.Bottom);
        Point[] pointer =
        [
            new Point(x - 5, plot.Top),
            new Point(x + 5, plot.Top),
            new Point(x, plot.Top + 7)
        ];
        using Brush pointerBrush = new SolidBrush(Color.White);
        graphics.FillPolygon(pointerBrush, pointer);
    }

    private Rectangle PlotRectangle()
    {
        return new Rectangle(
            LeftMargin,
            TopMargin,
            Math.Max(1, Width - LeftMargin - RightMargin),
            Math.Max(1, Height - TopMargin - 12));
    }

    private static int TimeToX(long timeMs, Rectangle plot, long durationMs)
    {
        double fraction = durationMs <= 0
            ? 0D
            : Math.Clamp(timeMs / (double)durationMs, 0D, 1D);
        return plot.Left + (int)Math.Round(plot.Width * fraction);
    }
}
