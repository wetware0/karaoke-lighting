using System.Diagnostics;
using System.Text.Json;
using KaraokeLightingController;

namespace KaraokeLightingStudio;

public sealed class StudioForm : Form
{
    private readonly string? initialShowPath;
    private readonly ToolStripButton playButton;
    private readonly ToolStripButton stopButton;
    private readonly ToolStripLabel timeLabel;
    private readonly Label trackLabel;
    private readonly Label detailLabel;
    private readonly StageView stageView;
    private readonly TimelineView timelineView;
    private readonly ToolStripStatusLabel statusLabel;
    private readonly System.Windows.Forms.Timer previewTimer;

    private StudioShowDocument? document;
    private StudioPlaybackModel? playback;
    private long positionMs;
    private long playStartedAt;
    private bool playing;

    public StudioForm(string? initialShowPath = null)
    {
        this.initialShowPath = initialShowPath;
        Text = "Karaoke Lighting Studio";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 620);
        Size = new Size(1240, 780);
        BackColor = Color.FromArgb(20, 22, 27);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 10F);

        ToolStrip tools = new()
        {
            GripStyle = ToolStripGripStyle.Hidden,
            BackColor = Color.FromArgb(36, 39, 46),
            ForeColor = Color.Gainsboro,
            Renderer = new DarkToolStripRenderer()
        };
        ToolStripButton openButton = new("Open show") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        playButton = new ToolStripButton("Play")
        {
            DisplayStyle = ToolStripItemDisplayStyle.Text,
            Enabled = false
        };
        stopButton = new ToolStripButton("Stop")
        {
            DisplayStyle = ToolStripItemDisplayStyle.Text,
            Enabled = false
        };
        timeLabel = new ToolStripLabel("0:00.000 / 0:00.000")
        {
            Alignment = ToolStripItemAlignment.Right
        };
        openButton.Click += async (_, _) => await ChooseShowAsync();
        playButton.Click += (_, _) => TogglePlayback();
        stopButton.Click += (_, _) => StopPlayback();
        tools.Items.Add(openButton);
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add(playButton);
        tools.Items.Add(stopButton);
        tools.Items.Add(timeLabel);
        Controls.Add(tools);

        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1,
            Padding = new Padding(14, 12, 14, 10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 195F));
        Controls.Add(root);
        root.BringToFront();

        Panel metadata = new()
        {
            Dock = DockStyle.Top,
            Height = 64,
            Margin = new Padding(0, 0, 0, 10)
        };
        trackLabel = new Label
        {
            Text = "No show open",
            Dock = DockStyle.Top,
            Height = 32,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = Color.White
        };
        detailLabel = new Label
        {
            Text = "Open a .klshow.json file to begin a virtual preview.",
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = Color.FromArgb(165, 173, 188)
        };
        metadata.Controls.Add(detailLabel);
        metadata.Controls.Add(trackLabel);
        root.Controls.Add(metadata, 0, 0);

        stageView = new StageView { Dock = DockStyle.Fill, Margin = new Padding(0) };
        root.Controls.Add(stageView, 0, 1);

        timelineView = new TimelineView { Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        timelineView.SeekRequested += (_, requested) => Seek(requested);
        root.Controls.Add(timelineView, 0, 2);

        StatusStrip status = new()
        {
            BackColor = Color.FromArgb(30, 33, 39),
            ForeColor = Color.FromArgb(175, 183, 196),
            SizingGrip = false
        };
        statusLabel = new ToolStripStatusLabel("Virtual preview only. No lighting hardware is opened.");
        status.Items.Add(statusLabel);
        Controls.Add(status);
        status.BringToFront();

        previewTimer = new System.Windows.Forms.Timer { Interval = 33 };
        previewTimer.Tick += (_, _) => RefreshPlayback();
        Shown += OnShownAsync;
        FormClosed += (_, _) => previewTimer.Dispose();
    }

    private async void OnShownAsync(object? sender, EventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(initialShowPath))
        {
            await LoadShowAsync(initialShowPath);
        }
    }

    private async Task ChooseShowAsync()
    {
        using OpenFileDialog dialog = new()
        {
            Title = "Open prepared lighting show",
            Filter = "Karaoke lighting shows (*.klshow.json)|*.klshow.json|JSON files (*.json)|*.json",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await LoadShowAsync(dialog.FileName);
        }
    }

    private async Task LoadShowAsync(string path)
    {
        PausePlayback();
        statusLabel.Text = "Opening show...";
        try
        {
            document = await StudioShowDocument.LoadAsync(path);
            playback = new StudioPlaybackModel(document.Show);
            positionMs = 0;
            timelineView.LightShow = document.Show;
            trackLabel.Text = $"{document.Show.Track.Artist} - {document.Show.Track.Title}";
            string cueText = document.HasCueFile
                ? $"{document.Show.Sections.Length} sections, {document.Show.Events.Length} events"
                : "Generated analysis only";
            detailLabel.Text =
                $"{document.Show.PerformanceMode}  |  {FormatTime(document.Show.Track.DurationMs)}  |  {cueText}";
            playButton.Enabled = true;
            stopButton.Enabled = true;
            Text = $"Karaoke Lighting Studio - {document.Show.Track.Artist} - {document.Show.Track.Title}";
            statusLabel.Text = $"Opened {document.ShowPath}. Virtual preview only.";
            RenderPosition();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            document = null;
            playback = null;
            playButton.Enabled = false;
            stopButton.Enabled = false;
            timelineView.LightShow = null;
            stageView.State = null;
            statusLabel.Text = exception.Message;
            MessageBox.Show(
                this,
                exception.Message,
                "Could not open show",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void TogglePlayback()
    {
        if (document is null || playback is null)
        {
            return;
        }

        if (playing)
        {
            PausePlayback();
            return;
        }

        if (positionMs >= document.Show.Track.DurationMs)
        {
            positionMs = 0;
            playback.ResetMovingHead();
        }

        playStartedAt = Stopwatch.GetTimestamp();
        playing = true;
        playButton.Text = "Pause";
        previewTimer.Start();
        RenderPosition();
    }

    private void PausePlayback()
    {
        if (playing)
        {
            positionMs = CurrentPositionMs();
        }
        playing = false;
        playButton.Text = "Play";
        previewTimer.Stop();
        RenderPosition();
    }

    private void StopPlayback()
    {
        playing = false;
        previewTimer.Stop();
        playButton.Text = "Play";
        positionMs = 0;
        playback?.ResetMovingHead();
        RenderPosition();
    }

    private void Seek(long requestedMs)
    {
        if (document is null)
        {
            return;
        }

        positionMs = Math.Clamp(requestedMs, 0, document.Show.Track.DurationMs);
        playback?.ResetMovingHead();
        if (playing)
        {
            playStartedAt = Stopwatch.GetTimestamp();
        }
        RenderPosition();
    }

    private void RefreshPlayback()
    {
        if (!playing || document is null)
        {
            return;
        }

        long current = CurrentPositionMs();
        if (current >= document.Show.Track.DurationMs)
        {
            positionMs = document.Show.Track.DurationMs;
            playing = false;
            previewTimer.Stop();
            playButton.Text = "Play";
        }
        RenderPosition();
    }

    private void RenderPosition()
    {
        if (document is null || playback is null)
        {
            timeLabel.Text = "0:00.000 / 0:00.000";
            return;
        }

        long current = playing ? CurrentPositionMs() : positionMs;
        current = Math.Clamp(current, 0, document.Show.Track.DurationMs);
        StudioFixtureState state = playback.At(current);
        stageView.State = state;
        timelineView.PositionMs = current;
        timeLabel.Text = $"{FormatTime(current)} / {FormatTime(document.Show.Track.DurationMs)}";
    }

    private long CurrentPositionMs()
    {
        if (!playing)
        {
            return positionMs;
        }
        return positionMs + (long)Stopwatch.GetElapsedTime(playStartedAt).TotalMilliseconds;
    }

    private static string FormatTime(long milliseconds)
    {
        TimeSpan value = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return value.TotalHours >= 1
            ? value.ToString("h\\:mm\\:ss\\.fff")
            : value.ToString("m\\:ss\\.fff");
    }

    private sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
    {
        public DarkToolStripRenderer()
            : base(new DarkColourTable())
        {
        }
    }

    private sealed class DarkColourTable : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => Color.FromArgb(36, 39, 46);
        public override Color ToolStripGradientMiddle => Color.FromArgb(36, 39, 46);
        public override Color ToolStripGradientEnd => Color.FromArgb(36, 39, 46);
        public override Color ButtonSelectedHighlight => Color.FromArgb(65, 71, 83);
        public override Color ButtonSelectedBorder => Color.FromArgb(92, 101, 118);
        public override Color ButtonPressedHighlight => Color.FromArgb(78, 85, 99);
        public override Color SeparatorDark => Color.FromArgb(65, 70, 80);
        public override Color SeparatorLight => Color.FromArgb(65, 70, 80);
    }
}
