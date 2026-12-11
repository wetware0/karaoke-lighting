namespace KaraokeLightingController;

internal static class Program
{
    private const string MutexName = @"Local\KaraokeLightingController.Singleton";

    [STAThread]
    private static int Main(string[] args)
    {
        bool manualRequested = args.Length > 0 &&
            args[0].Equals("manual", StringComparison.OrdinalIgnoreCase);
        bool shutdownRequested = ControllerCommandLine.IsShutdown(args);
        using Mutex mutex = new(true, MutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            if (!ControllerCommandServer.TrySend(args, TimeSpan.FromSeconds(3)))
            {
                ControllerLog.Write("Could not forward command to the resident controller.");
                return 2;
            }
            return 0;
        }

        LightingConfiguration configuration;
        try
        {
            configuration = LightingConfiguration.Load();
        }
        catch (LightingConfigurationException exception)
        {
            ControllerLog.Write(exception.Message);
            if (manualRequested)
            {
                ApplicationConfiguration.Initialize();
                MessageBox.Show(
                    exception.Message,
                    "Karaoke lighting controller",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 2;
            }

            if (LightingConfiguration.TryLoadLastKnownGood(out LightingConfiguration? lastKnownGood))
            {
                ControllerLog.Write("Invalid configuration: attempting safety blackout with the last-known-good transport.");
                return SendOneShotBlackout(lastKnownGood!);
            }

            ControllerLog.Write("Invalid configuration and no last-known-good transport is available for safety blackout.");
            return 2;
        }

        try
        {
            LightingConfiguration.SaveLastKnownGood(configuration);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or LightingConfigurationException)
        {
            ControllerLog.Write($"Could not update last-known-good configuration: {exception.Message}");
        }

        if (shutdownRequested)
        {
            ControllerLog.Write("Shutdown requested with no resident controller. Safety blackout applied.");
            return SendOneShotBlackout(configuration);
        }

        LightingOptions options;
        PlaybackHook? initialPlaybackHook = null;
        try
        {
            if (PlaybackHook.TryParse(args, configuration, out initialPlaybackHook))
            {
                if (initialPlaybackHook!.Kind is PlaybackHookKind.Pause or PlaybackHookKind.Stop)
                {
                    ControllerLog.Write(
                        $"Playback {initialPlaybackHook.Kind.ToString().ToLowerInvariant()} received with no resident controller. Safety blackout applied.");
                    return SendOneShotBlackout(configuration);
                }
                options = initialPlaybackHook.Track!;
            }
            else
            {
                options = LightingOptions.Parse(args, configuration);
            }
        }
        catch (ArgumentException exception)
        {
            ControllerLog.Write($"Invalid command: {exception.Message}");
            if (manualRequested)
            {
                ApplicationConfiguration.Initialize();
                MessageBox.Show(
                    exception.Message,
                    "Karaoke lighting controller",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 2;
            }

            return SendOneShotBlackout(configuration);
        }

        ApplicationConfiguration.Initialize();
        if (options.Command == LightingCommand.Blackout)
        {
            return SendOneShotBlackout(options.Configuration);
        }

        if (options.Command == LightingCommand.Manual)
        {
            return RunManual(options);
        }

        return RunHeadless(
            options,
            initialPlaybackHook?.PositionMilliseconds ?? 0,
            initialPlaybackHook?.DurationMilliseconds ?? 0);
    }

    private static int RunHeadless(
        LightingOptions options,
        long positionMilliseconds,
        long durationMilliseconds)
    {
        try
        {
            LightingEngine engine = new(options.Configuration);
            ControllerCommandServer commandServer = new();
            using HeadlessControllerContext context = new(engine, commandServer);
            commandServer.Start();
            engine.StartAsync(options, positionMilliseconds, durationMilliseconds).GetAwaiter().GetResult();
            ControllerLog.Write($"Resident headless controller started with {engine.OutputDescription}.");
            Application.Run(context);
            return 0;
        }
        catch (Exception exception) when (
            exception is DmxTransportException or IOException or UnauthorizedAccessException)
        {
            ControllerLog.Write($"Controller could not start: {exception.Message}");
            return 3;
        }
    }

    private static int RunManual(LightingOptions options)
    {
        try
        {
            using ControllerCommandServer commandServer = new();
            MainForm form = new(options);
            commandServer.CommandReceived += receivedArgs =>
            {
                if (!form.IsDisposed && form.IsHandleCreated)
                {
                    form.BeginInvoke(new Action(async () =>
                    {
                        if (ControllerCommandLine.IsShutdown(receivedArgs))
                        {
                            ControllerLog.Write("Shutdown requested.");
                            await form.ApplyOptionsAsync(LightingOptions.Parse([], options.Configuration));
                            form.Close();
                            return;
                        }

                        LightingOptions received;
                        try
                        {
                            received = LightingOptions.Parse(receivedArgs, options.Configuration);
                        }
                        catch (ArgumentException exception)
                        {
                            ControllerLog.Write(
                                $"Invalid forwarded manual command: {exception.Message}. Blackout applied.");
                            received = LightingOptions.Parse([], options.Configuration);
                        }
                        await form.ApplyOptionsAsync(received);
                    }));
                }
            };
            commandServer.Start();
            Application.Run(form);
            return 0;
        }
        catch (Exception exception) when (exception is DmxTransportException or ArgumentException)
        {
            ControllerLog.Write($"Manual controller could not start: {exception.Message}");
            MessageBox.Show(
                exception.Message,
                "Karaoke lighting controller",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 3;
        }
    }

    private static int SendOneShotBlackout(LightingConfiguration configuration)
    {
        try
        {
            using IDmxTransport output = DmxTransportFactory.Create(configuration);
            byte[] blackout = RigDmxMapper.Blackout();
            for (int count = 0; count < 3; count++)
            {
                output.Send(blackout);
            }
            ControllerLog.Write($"One-shot blackout sent through {output.Description}.");
            return 0;
        }
        catch (Exception exception) when (exception is DmxTransportException or System.Net.Sockets.SocketException)
        {
            ControllerLog.Write($"One-shot blackout failed: {exception.Message}");
            return 3;
        }
    }
}
