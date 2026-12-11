using System.Diagnostics;
using System.Net.Sockets;

namespace KaraokeLightingController;

public sealed class MainForm : Form
{
    private static readonly HttpClient CoverClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    private LightingOptions options;
    private readonly IDmxTransport sender;
    private readonly LiveAudioMonitor liveAudio;
    private readonly MovingHeadDirector movingHeadDirector;
    private readonly System.Windows.Forms.Timer outputTimer;
    private readonly TrackBar redSlider;
    private readonly TrackBar greenSlider;
    private readonly TrackBar blueSlider;
    private readonly Label redValue;
    private readonly Label greenValue;
    private readonly Label blueValue;
    private readonly Panel preview;
    private readonly Label status;
    private readonly NumericUpDown fadeSeconds;
    private readonly PictureBox cover;
    private readonly Label titleLabel;
    private readonly Label artistLabel;
    private readonly Label fileLabel;

    private RgbColor fadeStart;
    private RgbColor fadeTarget;
    private long fadeStartedAt;
    private TimeSpan fadeDuration;
    private bool updatingSliders;
    private string? lastSendError;
    private string artworkStatus = "no cover";
    private string activeSection = string.Empty;
    private int artworkRequest;
    private PreparedShowPlayer? preparedShow;
    private long performanceStartedAt;
    private bool rigPreviewActive;
    private long rigPreviewStartedAt;
    private long photoboothExpiresAt;
    private bool photoboothExpired;
    private long spotExpiresAt;
    private bool spotExpired;

    public MainForm(LightingOptions options)
    {
        this.options = options;
        sender = DmxTransportFactory.Create(options.Configuration);
        liveAudio = new LiveAudioMonitor();
        movingHeadDirector = new MovingHeadDirector();

        Text = "Karaoke lighting controller";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 590);
        Size = new Size(900, 650);
        BackColor = Color.FromArgb(28, 30, 34);
        ForeColor = Color.WhiteSmoke;
        Font = new Font("Segoe UI", 10F);

        TableLayoutPanel root = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(16)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        cover = new PictureBox
        {
            BackColor = Color.FromArgb(42, 45, 50),
            BorderStyle = BorderStyle.FixedSingle,
            Size = new Size(112, 112),
            SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new Padding(0, 0, 16, 12)
        };

        TableLayoutPanel metadata = new()
        {
            AutoSize = true,
            ColumnCount = 2,
            Dock = DockStyle.Top
        };
        metadata.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        metadata.Controls.Add(cover, 0, 0);
        metadata.SetRowSpan(cover, 3);
        titleLabel = CreateMetadataLabel(options.Title, 18F, FontStyle.Bold);
        artistLabel = CreateMetadataLabel(options.Artist, 12F, FontStyle.Regular);
        fileLabel = CreateMetadataLabel(
            string.IsNullOrWhiteSpace(options.FilePath) ? "No track file supplied" : options.FilePath,
            9F,
            FontStyle.Regular);
        metadata.Controls.Add(titleLabel, 1, 0);
        metadata.Controls.Add(artistLabel, 1, 1);
        metadata.Controls.Add(fileLabel, 1, 2);
        root.Controls.Add(metadata, 0, 0);

        TableLayoutPanel controls = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 8)
        };
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        root.Controls.Add(controls, 0, 1);

        TableLayoutPanel sliders = new()
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 5,
            Padding = new Padding(0, 8, 16, 0)
        };
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58));
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sliders.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        sliders.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sliders.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sliders.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sliders.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        sliders.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        controls.Controls.Add(sliders, 0, 0);

        (redSlider, redValue) = AddSlider(sliders, "Red", 0, Color.IndianRed);
        (greenSlider, greenValue) = AddSlider(sliders, "Green", 1, Color.LightGreen);
        (blueSlider, blueValue) = AddSlider(sliders, "Blue", 2, Color.LightSkyBlue);
        redSlider.ValueChanged += SliderChanged;
        greenSlider.ValueChanged += SliderChanged;
        blueSlider.ValueChanged += SliderChanged;

        preview = new Panel
        {
            BackColor = Color.Black,
            BorderStyle = BorderStyle.FixedSingle,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 0),
            MinimumSize = new Size(0, 80)
        };
        sliders.Controls.Add(preview, 0, 4);
        sliders.SetColumnSpan(preview, 3);

        FlowLayoutPanel presets = new()
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = true,
            Padding = new Padding(8)
        };
        controls.Controls.Add(presets, 1, 0);

        AddPreset(presets, "Red", new RgbColor(255, 0, 0), Color.Red);
        AddPreset(presets, "Green", new RgbColor(0, 255, 0), Color.Green);
        AddPreset(presets, "Blue", new RgbColor(0, 0, 255), Color.Blue);
        AddPreset(presets, "Yellow", new RgbColor(255, 255, 0), Color.Yellow);
        AddPreset(presets, "Magenta", new RgbColor(255, 0, 255), Color.Magenta);
        AddPreset(presets, "Cyan", new RgbColor(0, 255, 255), Color.Cyan);
        AddPreset(presets, "Warm", new RgbColor(255, 120, 35), Color.FromArgb(255, 120, 35));
        AddPreset(presets, "White", new RgbColor(255, 255, 255), Color.White);

        Button rigPreview = new()
        {
            Text = "90 sec preview",
            Width = 108,
            Height = 48,
            Margin = new Padding(6),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(58, 45, 88),
            ForeColor = Color.White
        };
        rigPreview.Click += (_, _) => StartRigPreview();
        presets.Controls.Add(rigPreview);

        Button blackout = new()
        {
            Text = "Blackout",
            Width = 108,
            Height = 48,
            Margin = new Padding(6),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Black,
            ForeColor = Color.White
        };
        blackout.Click += (_, _) => SetTarget(new RgbColor(0, 0, 0), false);
        presets.Controls.Add(blackout);

        FlowLayoutPanel footer = new()
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        footer.Controls.Add(new Label
        {
            Text = "Fade seconds",
            AutoSize = true,
            Margin = new Padding(0, 7, 8, 0)
        });
        fadeSeconds = new NumericUpDown
        {
            DecimalPlaces = 1,
            Increment = 0.1M,
            Minimum = 0,
            Maximum = 30,
            Value = 1,
            Width = 72
        };
        footer.Controls.Add(fadeSeconds);
        status = new Label
        {
            AutoSize = true,
            Margin = new Padding(18, 7, 0, 0),
            ForeColor = Color.LightGray,
            Text = ConnectionText()
        };
        footer.Controls.Add(status);
        root.Controls.Add(footer, 0, 2);

        fadeStart = new RgbColor(0, 0, 0);
        fadeTarget = fadeStart;
        outputTimer = new System.Windows.Forms.Timer { Interval = 33 };
        outputTimer.Tick += OutputTimerTick;
        outputTimer.Start();

        FormClosing += OnFormClosing;
        Shown += async (_, _) => await ApplyOptionsAsync(this.options);
    }

    public async Task ApplyOptionsAsync(LightingOptions updated)
    {
        int request = ++artworkRequest;
        long commandStartedAt = Stopwatch.GetTimestamp();
        performanceStartedAt = commandStartedAt;
        rigPreviewActive = false;
        preparedShow = null;
        activeSection = string.Empty;
        photoboothExpiresAt = 0;
        photoboothExpired = false;
        spotExpiresAt = 0;
        spotExpired = false;
        liveAudio.Stop();
        options = updated;
        Text = updated.Command switch
        {
            LightingCommand.Blackout => "Karaoke lighting controller - Blackout",
            LightingCommand.Karaoke => $"Karaoke lighting controller - {updated.Artist} - {updated.Title}",
            LightingCommand.Music => $"Music lighting controller - {updated.Artist} - {updated.Title}",
            LightingCommand.Photobooth => "Karaoke lighting controller - Photobooth",
            LightingCommand.Spot => "Karaoke lighting controller - Spot",
            _ => "Karaoke lighting controller - Manual"
        };
        titleLabel.Text = updated.Title;
        artistLabel.Text = updated.Artist;
        fileLabel.Text = string.IsNullOrWhiteSpace(updated.FilePath)
            ? "No track file supplied"
            : updated.FilePath;
        ClearCover();

        if (updated.Command == LightingCommand.Blackout)
        {
            artworkStatus = "blackout";
            SetTarget(new RgbColor(0, 0, 0), false);
            status.Text = ConnectionText();
            return;
        }

        if (updated.Command == LightingCommand.Manual)
        {
            artworkStatus = "manual control";
            status.Text = ConnectionText();
            return;
        }

        if (updated.Command == LightingCommand.Photobooth)
        {
            artworkStatus = $"photobooth, {updated.Configuration.Safety.PhotoboothTimeoutSeconds} second safety timer";
            photoboothExpiresAt = commandStartedAt +
                (long)(Stopwatch.Frequency * updated.Configuration.Safety.PhotoboothTimeoutSeconds);
            SetTarget(new RgbColor(255, 255, 255), false);
            status.Text = ConnectionText();
            return;
        }

        if (updated.Command == LightingCommand.Spot)
        {
            artworkStatus = $"spot, {updated.Configuration.BackgroundSpot.TimeoutSeconds} second safety timer";
            spotExpiresAt = commandStartedAt +
                (long)(Stopwatch.Frequency * updated.Configuration.BackgroundSpot.TimeoutSeconds);
            SetTarget(default, false);
            status.Text = ConnectionText();
            return;
        }

        if (updated.Command is LightingCommand.Karaoke or LightingCommand.Music &&
            !IsAvailableMediaSource(updated.FilePath))
        {
            options = LightingOptions.Parse([], updated.Configuration);
            artworkStatus = "audio file missing, blackout";
            titleLabel.Text = "Blackout";
            artistLabel.Text = string.Empty;
            SetTarget(new RgbColor(0, 0, 0), false);
            status.Text = ConnectionText();
            return;
        }

        liveAudio.TryStart();
        artworkStatus = "loading cover";
        status.Text = ConnectionText();
        await LoadArtworkAsync(updated, request);
        if (request == artworkRequest)
        {
            await TryStartPreparedShowAsync(updated, request, commandStartedAt);
            status.Text = ConnectionText();
        }
    }

    private Label CreateMetadataLabel(string text, float size, FontStyle style)
    {
        return new Label
        {
            Text = text,
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            ForeColor = Color.WhiteSmoke,
            Font = new Font("Segoe UI", size, style),
            Margin = new Padding(0, 2, 0, 2)
        };
    }

    private static (TrackBar Slider, Label Value) AddSlider(
        TableLayoutPanel parent,
        string name,
        int row,
        Color labelColor)
    {
        Label label = new()
        {
            Text = name,
            AutoSize = true,
            ForeColor = labelColor,
            Margin = new Padding(0, 18, 0, 0)
        };
        TrackBar slider = new()
        {
            Minimum = 0,
            Maximum = 255,
            TickFrequency = 32,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 0)
        };
        Label value = new()
        {
            Text = "0",
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleRight,
            Dock = DockStyle.Fill
        };
        parent.Controls.Add(label, 0, row);
        parent.Controls.Add(slider, 1, row);
        parent.Controls.Add(value, 2, row);
        return (slider, value);
    }

    private void AddPreset(FlowLayoutPanel parent, string text, RgbColor color, Color backColor)
    {
        Button button = new()
        {
            Text = text,
            Width = 108,
            Height = 48,
            Margin = new Padding(6),
            BackColor = backColor,
            ForeColor = backColor.GetBrightness() > 0.6F ? Color.Black : Color.White,
            FlatStyle = FlatStyle.Flat
        };
        button.Click += (_, _) => SetTarget(color, true);
        parent.Controls.Add(button);
    }

    private void SliderChanged(object? sender, EventArgs eventArgs)
    {
        if (updatingSliders)
        {
            return;
        }

        preparedShow = null;
        rigPreviewActive = false;
        fadeStart = new RgbColor((byte)redSlider.Value, (byte)greenSlider.Value, (byte)blueSlider.Value);
        fadeTarget = fadeStart;
        fadeDuration = TimeSpan.Zero;
        UpdatePreview(fadeTarget);
    }

    private void SetTarget(RgbColor target, bool useFade)
    {
        preparedShow = null;
        rigPreviewActive = false;
        fadeStart = CurrentColor();
        fadeTarget = target;
        fadeDuration = useFade ? TimeSpan.FromSeconds((double)fadeSeconds.Value) : TimeSpan.Zero;
        fadeStartedAt = Stopwatch.GetTimestamp();

        if (fadeDuration == TimeSpan.Zero)
        {
            UpdatePreview(fadeTarget);
        }
    }

    private RgbColor CurrentColor()
    {
        if (fadeDuration == TimeSpan.Zero)
        {
            return fadeTarget;
        }

        double elapsedSeconds = Stopwatch.GetElapsedTime(fadeStartedAt).TotalSeconds;
        double progress = Math.Clamp(elapsedSeconds / fadeDuration.TotalSeconds, 0, 1);
        if (progress >= 1)
        {
            fadeDuration = TimeSpan.Zero;
            return fadeTarget;
        }

        return new RgbColor(
            Interpolate(fadeStart.Red, fadeTarget.Red, progress),
            Interpolate(fadeStart.Green, fadeTarget.Green, progress),
            Interpolate(fadeStart.Blue, fadeTarget.Blue, progress));
    }

    private static byte Interpolate(byte start, byte end, double progress)
    {
        return (byte)Math.Clamp((int)Math.Round(start + ((end - start) * progress)), 0, 255);
    }

    private void OutputTimerTick(object? sender, EventArgs eventArgs)
    {
        long now = Stopwatch.GetTimestamp();
        SideWashScene scene;
        LightingCommand activeCommand = options.Command;
        if (activeCommand == LightingCommand.Photobooth &&
            !photoboothExpired &&
            now >= photoboothExpiresAt)
        {
            photoboothExpired = true;
            artworkStatus = "photobooth safety blackout";
            SetTarget(default, false);
            status.Text = ConnectionText();
        }
        if (activeCommand == LightingCommand.Photobooth && photoboothExpired)
        {
            activeCommand = LightingCommand.Blackout;
        }
        if (activeCommand == LightingCommand.Spot &&
            !spotExpired &&
            now >= spotExpiresAt)
        {
            spotExpired = true;
            artworkStatus = "spot safety blackout";
            SetTarget(default, false);
            status.Text = ConnectionText();
        }
        if (activeCommand == LightingCommand.Spot && spotExpired)
        {
            activeCommand = LightingCommand.Blackout;
        }
        if (rigPreviewActive)
        {
            long elapsedMs = (long)Stopwatch.GetElapsedTime(rigPreviewStartedAt, now).TotalMilliseconds;
            scene = RigPreview.Current(elapsedMs);
            activeSection = scene.Section;
            activeCommand = LightingCommand.Music;
            if (scene.Finished)
            {
                rigPreviewActive = false;
                activeSection = string.Empty;
                fadeStart = default;
                fadeTarget = default;
                fadeDuration = TimeSpan.Zero;
                scene = new SideWashScene(default, default, false);
                activeCommand = LightingCommand.Blackout;
            }
        }
        else if (preparedShow is not null)
        {
            scene = preparedShow.Current();
            activeSection = scene.Section;
            if (scene.Finished)
            {
                preparedShow = null;
                activeSection = string.Empty;
                liveAudio.Stop();
                fadeStart = default;
                fadeTarget = default;
                fadeDuration = TimeSpan.Zero;
                scene = new SideWashScene(default, default, false);
            }
        }
        else
        {
            activeSection = string.Empty;
            RgbColor color = CurrentColor();
            scene = new SideWashScene(color, color, false);
        }

        SideWashScene movingHeadSource = scene;
        if (!rigPreviewActive && activeCommand is (LightingCommand.Karaoke or LightingCommand.Music))
        {
            scene = LiveAudioSceneMixer.Apply(scene, liveAudio.Current, now);
        }

        UpdatePreview(Average(scene.Left, scene.Right));
        MovingHeadLook movingHead = activeCommand == LightingCommand.Spot
            ? MovingHeadLook.Spot(
                (byte)options.Configuration.BackgroundSpot.Pan,
                (byte)options.Configuration.BackgroundSpot.Tilt,
                (byte)options.Configuration.BackgroundSpot.MovementSpeed)
            : movingHeadDirector.Current(
                activeCommand,
                movingHeadSource,
                performanceStartedAt,
                now);
        if (scene.BackgroundStrobeActive)
        {
            movingHead = movingHead with
            {
                Pan = (byte)options.Configuration.BackgroundSpot.Pan,
                Tilt = (byte)options.Configuration.BackgroundSpot.Tilt,
                PanTiltSpeed = (byte)options.Configuration.BackgroundSpot.MovementSpeed
            };
        }
        CentreParLook centre = CentreParDirector.Current(activeCommand, scene);
        byte[] dmxSlots = RigDmxMapper.BuildRig(scene.Left, scene.Right, centre, movingHead);

        try
        {
            this.sender.Send(dmxSlots);
            if (lastSendError is not null || this.sender.FramesSent % 30 == 1)
            {
                lastSendError = null;
                status.ForeColor = Color.LightGray;
                status.Text = $"{ConnectionText()} | frames {this.sender.FramesSent:N0}";
            }
        }
        catch (Exception exception) when (
            exception is SocketException or ObjectDisposedException or DmxTransportException)
        {
            if (!string.Equals(lastSendError, exception.Message, StringComparison.Ordinal))
            {
                lastSendError = exception.Message;
                status.ForeColor = Color.LightCoral;
                status.Text = $"DMX send failed: {exception.Message}";
            }
        }
    }

    private void UpdatePreview(RgbColor color)
    {
        preview.BackColor = color.ToDrawingColor();
        updatingSliders = true;
        redSlider.Value = color.Red;
        greenSlider.Value = color.Green;
        blueSlider.Value = color.Blue;
        redValue.Text = color.Red.ToString();
        greenValue.Text = color.Green.ToString();
        blueValue.Text = color.Blue.ToString();
        updatingSliders = false;
    }

    private void StartRigPreview()
    {
        preparedShow = null;
        liveAudio.Stop();
        fadeStart = default;
        fadeTarget = default;
        fadeDuration = TimeSpan.Zero;
        rigPreviewStartedAt = Stopwatch.GetTimestamp();
        performanceStartedAt = rigPreviewStartedAt;
        rigPreviewActive = true;
        artworkStatus = "90 second rig preview";
        status.Text = ConnectionText();
    }

    private static RgbColor Average(RgbColor first, RgbColor second)
    {
        return new RgbColor(
            (byte)((first.Red + second.Red) / 2),
            (byte)((first.Green + second.Green) / 2),
            (byte)((first.Blue + second.Blue) / 2));
    }

    private string ConnectionText()
    {
        string liveState = options.Command is LightingCommand.Karaoke or LightingCommand.Music
            ? $" | {LiveAudioText()}"
            : string.Empty;
        string cueState = activeSection.Length > 0 ? $" | cue {activeSection}" : string.Empty;
        string headState = movingHeadDirector.ActiveProfile is { } profile
            ? $" | head {profile.ToString().ToLowerInvariant()}"
            : string.Empty;
        return $"{sender.Description} | {sender.State} | DMX left 12-14, right 15-17 | {artworkStatus}{liveState}{cueState}{headState}";
    }

    private string LiveAudioText()
    {
        LiveAudioSnapshot audio = liveAudio.Current;
        if (liveAudio.State == "active" && audio.IsFresh(Stopwatch.GetTimestamp()))
        {
            return $"live audio {audio.Level:P0}, bass {audio.Bass:P0}";
        }

        return $"live audio {liveAudio.State}";
    }

    private async Task LoadArtworkAsync(LightingOptions trackOptions, int request)
    {
        byte[]? bytes = null;
        if (!string.IsNullOrWhiteSpace(trackOptions.FilePath))
        {
            try
            {
                TrackArtwork? artwork = await Task.Run(() => TrackArtworkReader.ReadEmbedded(trackOptions.FilePath));
                if (request != artworkRequest)
                {
                    return;
                }
                bytes = artwork?.Data;
                if (bytes is not null)
                {
                    artworkStatus = "embedded cover";
                }
            }
            catch
            {
                artworkStatus = "tag read failed";
            }
        }

        if (bytes is null &&
            Uri.TryCreate(trackOptions.CoverUrl, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            try
            {
                bytes = await CoverClient.GetByteArrayAsync(uri);
                if (request != artworkRequest)
                {
                    return;
                }
                artworkStatus = "remote cover";
            }
            catch
            {
                artworkStatus = "cover unavailable";
            }
        }

        if (bytes is null)
        {
            cover.BackColor = Color.FromArgb(55, 35, 35);
            if (trackOptions.Command is LightingCommand.Karaoke or LightingCommand.Music)
            {
                artworkStatus = Uri.TryCreate(trackOptions.FilePath, UriKind.Absolute, out _)
                    ? "URL source, fallback palette"
                    : "no cover, fallback palette";
                SetTarget(CoverPalette.FromTrackIdentity(trackOptions.Artist, trackOptions.Title), true);
            }
            return;
        }

        try
        {
            using MemoryStream stream = new(bytes);
            using Image decoded = Image.FromStream(stream);
            Bitmap bitmap = new(decoded);
            if (request != artworkRequest)
            {
                bitmap.Dispose();
                return;
            }
            cover.Image = bitmap;

            if (trackOptions.Command is LightingCommand.Karaoke or LightingCommand.Music)
            {
                CoverPaletteAnalysis coverAnalysis = CoverPalette.Analyze(bitmap);
                TrackPalette palette = PaletteBuilder.ForTrack(
                    trackOptions.Artist,
                    trackOptions.Title,
                    coverAnalysis.Primary,
                    coverAnalysis.Confidence);
                if (coverAnalysis.Primary is null)
                {
                    artworkStatus = "pale cover, fallback palette";
                }
                SetTarget(palette.Primary, true);
            }
        }
        catch
        {
            artworkStatus = "cover decode failed";
            cover.BackColor = Color.FromArgb(55, 35, 35);
            if (trackOptions.Command is LightingCommand.Karaoke or LightingCommand.Music)
            {
                SetTarget(CoverPalette.FromTrackIdentity(trackOptions.Artist, trackOptions.Title), true);
            }
        }
    }

    private async Task TryStartPreparedShowAsync(
        LightingOptions trackOptions,
        int request,
        long commandStartedAt)
    {
        if (!File.Exists(trackOptions.FilePath))
        {
            return;
        }

        try
        {
            PreparedLightShow? show = await ShowLibrary.LoadForTrackAsync(trackOptions.FilePath);
            if (request != artworkRequest || show is null)
            {
                return;
            }

            string requestedMode = trackOptions.Command == LightingCommand.Karaoke ? "karaoke" : "music";
            if (!show.PerformanceMode.Equals(requestedMode, StringComparison.OrdinalIgnoreCase))
            {
                artworkStatus = $"{artworkStatus}, prepared show is for {show.PerformanceMode}";
                return;
            }

            preparedShow = new PreparedShowPlayer(show, commandStartedAt);
            artworkStatus = $"{artworkStatus}, prepared show";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            artworkStatus = $"{artworkStatus}, show unavailable";
        }
    }

    private static bool IsAvailableMediaSource(string source)
    {
        if (File.Exists(source))
        {
            return true;
        }

        return Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private void ClearCover()
    {
        Image? previous = cover.Image;
        cover.Image = null;
        previous?.Dispose();
        cover.BackColor = Color.FromArgb(42, 45, 50);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs eventArgs)
    {
        outputTimer.Stop();
        try
        {
            for (int count = 0; count < 3; count++)
            {
                this.sender.Send(RigDmxMapper.Blackout());
            }
        }
        catch (Exception exception) when (
            exception is SocketException or ObjectDisposedException or DmxTransportException)
        {
        }

        this.sender.Dispose();
        liveAudio.Dispose();
        cover.Image?.Dispose();
    }
}
