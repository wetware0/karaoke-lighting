using System.Diagnostics;

namespace KaraokeLightingController;

internal sealed class LightingEngine : IDisposable
{
    private static readonly TimeSpan OutputInterval = TimeSpan.FromMilliseconds(33);
    private static readonly HttpClient CoverClient = new()
    {
        Timeout = TimeSpan.FromSeconds(2)
    };

    private readonly LightingConfiguration configuration;
    private readonly IDmxTransport output;
    private readonly LiveAudioMonitor liveAudio = new();
    private readonly MovingHeadDirector movingHead = new();
    private readonly object stateSync = new();
    private readonly System.Threading.Timer outputTimer;

    private LightingOptions current;
    private PreparedShowPlayback? preparedShow;
    private RgbColor fallbackLeft;
    private RgbColor fallbackRight;
    private long performanceStartedAt;
    private long playbackPausedAt;
    private long playbackDurationMilliseconds;
    private long photoboothExpiresAt;
    private long spotExpiresAt;
    private long blackoutStartedAt;
    private string showPath = string.Empty;
    private string activeSection = string.Empty;
    private string runtimeState = "starting";
    private int commandVersion;
    private int outputBusy;
    private long nextStatusAt;
    private string? lastOutputError;
    private bool disposed;

    public event Action? BlackoutIdleExpired;

    public LightingEngine(LightingConfiguration configuration)
        : this(configuration, DmxTransportFactory.Create(configuration))
    {
    }

    internal LightingEngine(LightingConfiguration configuration, IDmxTransport output)
    {
        this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        this.output = output ?? throw new ArgumentNullException(nameof(output));
        current = LightingOptions.Parse([], configuration);
        outputTimer = new System.Threading.Timer(OutputTick);
        ControllerLog.Write($"Output opened: {output.Description}.");
    }

    public string OutputDescription => output.Description;

    public async Task StartAsync(
        LightingOptions initialOptions,
        long positionMilliseconds = 0,
        long durationMilliseconds = 0)
    {
        outputTimer.Change(TimeSpan.Zero, OutputInterval);
        await ApplyOptionsAsync(initialOptions, positionMilliseconds, durationMilliseconds);
    }

    public async Task ApplyOptionsAsync(
        LightingOptions options,
        long positionMilliseconds = 0,
        long durationMilliseconds = 0)
    {
        ArgumentNullException.ThrowIfNull(options);
        int version = Interlocked.Increment(ref commandVersion);
        long startedAt = Stopwatch.GetTimestamp();
        long timelineStartedAt = StartTimestampFor(positionMilliseconds, startedAt);

        lock (stateSync)
        {
            current = options;
            preparedShow = null;
            fallbackLeft = default;
            fallbackRight = default;
            performanceStartedAt = timelineStartedAt;
            playbackPausedAt = 0;
            playbackDurationMilliseconds = Math.Max(0, durationMilliseconds);
            photoboothExpiresAt = options.Command == LightingCommand.Photobooth
                ? startedAt +
                    (long)(Stopwatch.Frequency * configuration.Safety.PhotoboothTimeoutSeconds)
                : 0;
            spotExpiresAt = options.Command == LightingCommand.Spot
                ? startedAt +
                    (long)(Stopwatch.Frequency * configuration.BackgroundSpot.TimeoutSeconds)
                : 0;
            blackoutStartedAt = options.Command == LightingCommand.Blackout ? startedAt : 0;
            showPath = string.Empty;
            activeSection = string.Empty;
            runtimeState = options.Command switch
            {
                LightingCommand.Photobooth => "photobooth",
                LightingCommand.Spot => "spot",
                _ => "applying command"
            };
            if (options.Command == LightingCommand.Photobooth)
            {
                fallbackLeft = new RgbColor(255, 255, 255);
                fallbackRight = fallbackLeft;
            }
            liveAudio.Stop();
        }
        ControllerLog.Write(CommandDescription(options));

        if (options.Command == LightingCommand.Blackout)
        {
            SetSimpleState(version, "blackout");
            return;
        }

        if (options.Command is LightingCommand.Photobooth or LightingCommand.Spot)
        {
            return;
        }

        if (options.Command is not (LightingCommand.Karaoke or LightingCommand.Music) ||
            !IsAvailableMediaSource(options))
        {
            SetBlackout(version, "invalid or unsupported command");
            return;
        }

        try
        {
            TrackPalette immediatePalette = PaletteBuilder.ForTrack(options.Artist, options.Title);
            lock (stateSync)
            {
                if (version != commandVersion)
                {
                    return;
                }
                fallbackLeft = immediatePalette.Primary;
                fallbackRight = immediatePalette.Secondary;
                runtimeState = "live fallback, preparing show";
                liveAudio.TryStart();
            }

            Task<TrackPalette> paletteTask = ResolvePaletteAsync(options);
            Task<PreparedShowLoadResult> showTask = PortableShowLibrary.LoadForTrackAsync(
                options,
                configuration);
            await Task.WhenAll(paletteTask, showTask);
            if (version != Volatile.Read(ref commandVersion))
            {
                return;
            }

            TrackPalette palette = await paletteTask;
            PreparedShowLoadResult showResult = await showTask;
            PreparedLightShow? show = showResult.Show;
            if (show is null)
            {
                ControllerLog.Write(
                    $"Prepared show unavailable for {options.Artist} - {options.Title}: {showResult.Reason}.");
            }

            lock (stateSync)
            {
                if (version != commandVersion)
                {
                    return;
                }
                fallbackLeft = palette.Primary;
                fallbackRight = palette.Secondary;
                if (show is null)
                {
                    preparedShow = null;
                }
                else
                {
                    long readyAt = Stopwatch.GetTimestamp();
                    long readyPosition = PlaybackPositionMilliseconds(
                        performanceStartedAt,
                        playbackPausedAt,
                        readyAt);
                    preparedShow = new PreparedShowPlayback(
                        show,
                        StartTimestampFor(readyPosition, readyAt),
                        options.Command);
                    if (playbackPausedAt != 0)
                    {
                        preparedShow.PauseAt(readyPosition, readyAt);
                    }
                }
                showPath = show is null ? string.Empty : showResult.Resolution?.ShowPath ?? string.Empty;
                runtimeState = playbackPausedAt != 0
                    ? show is null
                        ? "live fallback paused by Digital Center"
                        : "prepared show paused by Digital Center"
                    : show is null
                        ? $"live fallback, {showResult.Reason}"
                        : "prepared show";
                liveAudio.TryStart();
            }
        }
        catch (Exception exception)
        {
            ControllerLog.Write($"Track preparation failed: {exception.Message}");
            if (version == Volatile.Read(ref commandVersion))
            {
                TrackPalette fallback = PaletteBuilder.ForTrack(options.Artist, options.Title);
                lock (stateSync)
                {
                    if (version == commandVersion)
                    {
                        fallbackLeft = fallback.Primary;
                        fallbackRight = fallback.Secondary;
                        runtimeState = "live fallback";
                        liveAudio.TryStart();
                    }
                }
            }
        }
    }

    public Task ApplyArgumentsAsync(string[] args)
    {
        try
        {
            if (PlaybackHook.TryParse(args, configuration, out PlaybackHook? hook))
            {
                return ApplyPlaybackHookAsync(hook!);
            }
        }
        catch (ArgumentException exception)
        {
            ControllerLog.Write($"Invalid playback hook: {exception.Message}. Blackout applied.");
            return ApplyOptionsAsync(LightingOptions.Parse([], configuration));
        }

        LightingOptions options;
        try
        {
            options = LightingOptions.Parse(args, configuration);
        }
        catch (ArgumentException exception)
        {
            ControllerLog.Write($"Invalid forwarded command: {exception.Message}. Blackout applied.");
            options = LightingOptions.Parse([], configuration);
        }
        return ApplyOptionsAsync(options);
    }

    private Task ApplyPlaybackHookAsync(PlaybackHook hook)
    {
        return hook.Kind switch
        {
            PlaybackHookKind.Start => ApplyOptionsAsync(
                hook.Track!,
                hook.PositionMilliseconds,
                hook.DurationMilliseconds),
            PlaybackHookKind.Pause => ApplyPlaybackPauseAsync(hook),
            PlaybackHookKind.Resume => ApplyPlaybackResumeAsync(hook),
            PlaybackHookKind.Stop => ApplyOptionsAsync(LightingOptions.Parse([], configuration)),
            _ => Task.CompletedTask
        };
    }

    private Task ApplyPlaybackPauseAsync(PlaybackHook hook)
    {
        long now = Stopwatch.GetTimestamp();
        bool accepted;
        lock (stateSync)
        {
            accepted = current.Command is LightingCommand.Karaoke or LightingCommand.Music;
            if (accepted)
            {
                performanceStartedAt = StartTimestampFor(hook.PositionMilliseconds, now);
                playbackPausedAt = now;
                if (hook.DurationMilliseconds > 0)
                {
                    playbackDurationMilliseconds = hook.DurationMilliseconds;
                }
                preparedShow?.PauseAt(hook.PositionMilliseconds, now);
                runtimeState = "paused by Digital Center";
            }
        }

        ControllerLog.Write(accepted
            ? $"Digital Center paused playback at {hook.PositionMilliseconds} ms."
            : "Digital Center pause ignored because no music or karaoke track is active.");
        return Task.CompletedTask;
    }

    private Task ApplyPlaybackResumeAsync(PlaybackHook hook)
    {
        LightingOptions track = hook.Track!;
        long now = Stopwatch.GetTimestamp();
        bool resumedExisting;
        lock (stateSync)
        {
            resumedExisting = IsSameLogicalTrack(current, track);
            if (resumedExisting)
            {
                current = track;
                performanceStartedAt = StartTimestampFor(hook.PositionMilliseconds, now);
                playbackPausedAt = 0;
                if (hook.DurationMilliseconds > 0)
                {
                    playbackDurationMilliseconds = hook.DurationMilliseconds;
                }
                preparedShow?.ResumeAt(hook.PositionMilliseconds, now);
                runtimeState = preparedShow is null ? "live fallback" : "prepared show";
                liveAudio.TryStart();
            }
        }

        if (!resumedExisting)
        {
            ControllerLog.Write(
                $"Digital Center resumed a different track at {hook.PositionMilliseconds} ms. Loading it as the active track.");
            return ApplyOptionsAsync(
                track,
                hook.PositionMilliseconds,
                hook.DurationMilliseconds);
        }

        ControllerLog.Write(
            $"Digital Center resumed playback at {hook.PositionMilliseconds} ms" +
            (hook.DurationMilliseconds > 0 ? $" of {hook.DurationMilliseconds} ms." : "."));
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        outputTimer.Change(Timeout.Infinite, Timeout.Infinite);
        outputTimer.Dispose();
        liveAudio.Dispose();
        try
        {
            byte[] blackout = RigDmxMapper.Blackout();
            for (int count = 0; count < 3; count++)
            {
                output.Send(blackout);
            }
        }
        catch (Exception exception)
        {
            ControllerLog.Write($"Shutdown blackout failed: {exception.Message}");
        }
        output.Dispose();
        ControllerLog.Write("Controller stopped.");
    }

    private void OutputTick(object? state)
    {
        if (disposed || Interlocked.Exchange(ref outputBusy, 1) != 0)
        {
            return;
        }

        try
        {
            long now = Stopwatch.GetTimestamp();
            LightingCommand command;
            PreparedShowPlayback? showPlayer;
            RgbColor left;
            RgbColor right;
            long startedAt;
            long explicitPauseAt;
            long photoExpiry;
            long spotExpiry;
            bool blackoutIdleDue;
            int renderedVersion;
            lock (stateSync)
            {
                command = current.Command;
                showPlayer = preparedShow;
                left = fallbackLeft;
                right = fallbackRight;
                startedAt = performanceStartedAt;
                explicitPauseAt = playbackPausedAt;
                photoExpiry = photoboothExpiresAt;
                spotExpiry = spotExpiresAt;
                renderedVersion = commandVersion;
                blackoutIdleDue = command == LightingCommand.Blackout &&
                    BlackoutIdleShutdown.HasExpired(
                        blackoutStartedAt,
                        now,
                        configuration.Safety.BlackoutShutdownMinutes);
            }

            if (command == LightingCommand.Photobooth && now >= photoExpiry)
            {
                if (!SetBlackout(renderedVersion, "photobooth safety blackout"))
                {
                    return;
                }
                ControllerLog.Write("Photobooth safety timer expired. Blackout applied.");
                command = LightingCommand.Blackout;
                showPlayer = null;
                left = default;
                right = default;
            }

            if (command == LightingCommand.Spot && now >= spotExpiry)
            {
                if (!SetBlackout(renderedVersion, "spot safety blackout"))
                {
                    return;
                }
                ControllerLog.Write("Spot safety timer expired. Blackout applied.");
                command = LightingCommand.Blackout;
                showPlayer = null;
                left = default;
                right = default;
            }

            LiveAudioSnapshot audio = liveAudio.Current;
            long renderNow = explicitPauseAt == 0 ? now : explicitPauseAt;
            if (showPlayer is not null)
            {
                PreparedPlaybackTransition transition = showPlayer.Observe(audio, now);
                renderNow = showPlayer.EffectiveNow(now);
                if (transition != PreparedPlaybackTransition.None)
                {
                    bool paused = transition == PreparedPlaybackTransition.Paused;
                    bool transitionAccepted;
                    lock (stateSync)
                    {
                        transitionAccepted = renderedVersion == commandVersion &&
                            ReferenceEquals(showPlayer, preparedShow);
                        if (transitionAccepted)
                        {
                            runtimeState = paused
                                ? "prepared show paused on unexpected silence"
                                : "prepared show";
                        }
                    }
                    if (transitionAccepted)
                    {
                        ControllerLog.Write(paused
                            ? "Prepared show paused after unexpected output silence."
                            : "Prepared show resumed when output audio returned.");
                    }
                }
            }

            SideWashScene scene;
            if (command == LightingCommand.Blackout)
            {
                scene = new SideWashScene(default, default, false);
            }
            else if (command == LightingCommand.Photobooth)
            {
                scene = new SideWashScene(
                    new RgbColor(255, 255, 255),
                    new RgbColor(255, 255, 255),
                    false,
                    "photobooth");
            }
            else if (showPlayer is not null)
            {
                scene = showPlayer.Current(now);
                if (scene.Finished)
                {
                    if (!SetBlackout(renderedVersion, "show finished"))
                    {
                        return;
                    }
                    command = LightingCommand.Blackout;
                    scene = new SideWashScene(default, default, false);
                }
            }
            else
            {
                scene = new SideWashScene(left, right, false);
            }

            SideWashScene movingHeadSource = scene;
            if (command is LightingCommand.Karaoke or LightingCommand.Music &&
                explicitPauseAt == 0 &&
                showPlayer?.IsPaused != true)
            {
                scene = LiveAudioSceneMixer.Apply(scene, audio, now);
            }

            MovingHeadLook head = command == LightingCommand.Spot
                ? MovingHeadLook.Spot(
                    (byte)configuration.BackgroundSpot.Pan,
                    (byte)configuration.BackgroundSpot.Tilt,
                    (byte)configuration.BackgroundSpot.MovementSpeed)
                : movingHead.Current(command, movingHeadSource, startedAt, renderNow);
            if (scene.BackgroundStrobeActive)
            {
                head = head with
                {
                    Pan = (byte)configuration.BackgroundSpot.Pan,
                    Tilt = (byte)configuration.BackgroundSpot.Tilt,
                    PanTiltSpeed = (byte)configuration.BackgroundSpot.MovementSpeed
                };
            }
            CentreParLook centre = CentreParDirector.Current(command, scene);
            if (blackoutIdleDue)
            {
                bool stillIdle;
                lock (stateSync)
                {
                    stillIdle = renderedVersion == commandVersion &&
                        current.Command == LightingCommand.Blackout &&
                        BlackoutIdleShutdown.HasExpired(
                            blackoutStartedAt,
                            now,
                            configuration.Safety.BlackoutShutdownMinutes);
                    if (stillIdle)
                    {
                        blackoutStartedAt = 0;
                    }
                }
                if (stillIdle)
                {
                    ControllerLog.Write(
                        $"Blackout remained idle for {configuration.Safety.BlackoutShutdownMinutes} minutes. " +
                        "Controller is shutting down.");
                    BlackoutIdleExpired?.Invoke();
                }
            }

            output.Send(RigDmxMapper.BuildRig(scene.Left, scene.Right, centre, head));
            lock (stateSync)
            {
                activeSection = scene.Section;
                lastOutputError = null;
            }

            if (now >= nextStatusAt)
            {
                nextStatusAt = now + Stopwatch.Frequency;
                WriteStatus();
            }
        }
        catch (Exception exception) when (
            exception is DmxTransportException or ObjectDisposedException or System.Net.Sockets.SocketException)
        {
            bool changed;
            lock (stateSync)
            {
                changed = !string.Equals(lastOutputError, exception.Message, StringComparison.Ordinal);
                lastOutputError = exception.Message;
                runtimeState = "output failed";
            }
            if (changed)
            {
                ControllerLog.Write($"DMX output failed: {exception.Message}");
            }
        }
        finally
        {
            Volatile.Write(ref outputBusy, 0);
        }
    }

    private void WriteStatus()
    {
        LightingOptions options;
        string section;
        string prepared;
        string state;
        PreparedShowPlayback? showPlayer;
        long startedAt;
        long pausedAt;
        long durationMilliseconds;
        lock (stateSync)
        {
            options = current;
            section = activeSection;
            prepared = showPath;
            state = runtimeState;
            showPlayer = preparedShow;
            startedAt = performanceStartedAt;
            pausedAt = playbackPausedAt;
            durationMilliseconds = playbackDurationMilliseconds;
        }
        long now = Stopwatch.GetTimestamp();
        bool isMedia = options.Command is LightingCommand.Karaoke or LightingCommand.Music;
        bool isPaused = isMedia && (pausedAt != 0 || showPlayer?.IsPaused == true);
        long positionMilliseconds = !isMedia
            ? 0
            : showPlayer?.ElapsedMilliseconds(now) ??
                PlaybackPositionMilliseconds(startedAt, pausedAt, now);
        ControllerLog.WriteStatus(new ControllerRuntimeStatus(
            DateTimeOffset.Now,
            options.Command.ToString().ToLowerInvariant(),
            options.Artist,
            options.Title,
            string.IsNullOrWhiteSpace(options.FilePath) &&
                DigitalCenterSharedTrack.TryParse(options.CoverUrl, options.Command, out _)
                    ? "Digital Center shared track"
                    : options.FilePath,
            prepared,
            section,
            output.Description,
            output.State,
            output.FramesSent,
            liveAudio.State,
            state,
            !isMedia ? "inactive" : isPaused ? "paused" : "playing",
            positionMilliseconds,
            durationMilliseconds));
    }

    private static async Task<TrackPalette> ResolvePaletteAsync(LightingOptions options)
    {
        RgbColor? coverPrimary = null;
        double coverConfidence = 0;
        byte[]? artworkBytes = null;
        if (File.Exists(options.FilePath))
        {
            artworkBytes = await Task.Run(() =>
            {
                TrackArtwork? artwork = TrackArtworkReader.ReadEmbedded(options.FilePath);
                return artwork?.Data;
            });
        }

        if (artworkBytes is null &&
            Uri.TryCreate(options.CoverUrl, UriKind.Absolute, out Uri? coverUri) &&
            (coverUri.Scheme == Uri.UriSchemeHttp || coverUri.Scheme == Uri.UriSchemeHttps))
        {
            try
            {
                artworkBytes = await CoverClient.GetByteArrayAsync(coverUri);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                ControllerLog.Write($"Shared cover artwork unavailable ({exception.GetType().Name}).");
            }
        }

        if (artworkBytes is not null)
        {
            try
            {
                using MemoryStream stream = new(artworkBytes);
                using Image decoded = Image.FromStream(stream);
                using Bitmap bitmap = new(decoded);
                CoverPaletteAnalysis analysis = CoverPalette.Analyze(bitmap);
                coverPrimary = analysis.Primary;
                coverConfidence = analysis.Confidence;
            }
            catch (ArgumentException exception)
            {
                ControllerLog.Write($"Cover artwork could not be decoded: {exception.Message}");
            }
        }

        return PaletteBuilder.ForTrack(options.Artist, options.Title, coverPrimary, coverConfidence);
    }

    private void SetSimpleState(int version, string state)
    {
        lock (stateSync)
        {
            if (version == commandVersion)
            {
                runtimeState = state;
            }
        }
    }

    private bool SetBlackout(int version, string reason)
    {
        lock (stateSync)
        {
            if (version != commandVersion)
            {
                return false;
            }
            current = LightingOptions.Parse([], configuration);
            preparedShow = null;
            fallbackLeft = default;
            fallbackRight = default;
            playbackPausedAt = 0;
            playbackDurationMilliseconds = 0;
            blackoutStartedAt = Stopwatch.GetTimestamp();
            activeSection = string.Empty;
            runtimeState = reason;
            liveAudio.Stop();
            return true;
        }
    }

    private static bool IsAvailableMediaSource(LightingOptions options)
    {
        if (File.Exists(options.FilePath))
        {
            return true;
        }
        if (Uri.TryCreate(options.FilePath, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return true;
        }
        return DigitalCenterSharedTrack.TryParse(options.CoverUrl, options.Command, out _);
    }

    private static string CommandDescription(LightingOptions options)
    {
        return options.Command switch
        {
            LightingCommand.Karaoke or LightingCommand.Music =>
                $"Command {options.Command}: {options.Artist} - {options.Title} | " +
                (string.IsNullOrWhiteSpace(options.FilePath) ? "Digital Center shared track" : options.FilePath),
            _ => $"Command {options.Command}."
        };
    }

    private static bool IsSameLogicalTrack(LightingOptions first, LightingOptions second)
    {
        return first.Command == second.Command &&
            first.Command is LightingCommand.Karaoke or LightingCommand.Music &&
            first.Artist.Equals(second.Artist, StringComparison.OrdinalIgnoreCase) &&
            first.Title.Equals(second.Title, StringComparison.OrdinalIgnoreCase);
    }

    private static long StartTimestampFor(long positionMilliseconds, long now)
    {
        long safePosition = Math.Max(0, positionMilliseconds);
        long elapsedTicks = (long)(safePosition * (double)Stopwatch.Frequency / 1000D);
        return now - elapsedTicks;
    }

    private static long PlaybackPositionMilliseconds(long startedAt, long pausedAt, long now)
    {
        long clockNow = pausedAt == 0 ? now : pausedAt;
        long elapsedTicks = Math.Max(0, clockNow - startedAt);
        return (long)(elapsedTicks * 1000D / Stopwatch.Frequency);
    }
}
