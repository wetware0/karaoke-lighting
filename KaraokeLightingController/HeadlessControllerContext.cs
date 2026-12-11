namespace KaraokeLightingController;

internal sealed class HeadlessControllerContext : ApplicationContext
{
    private readonly LightingEngine engine;
    private readonly ControllerCommandServer commandServer;
    private readonly System.Windows.Forms.Timer shutdownTimer;
    private int shutdownStarted;
    private int shutdownReady;
    private int disposed;

    public HeadlessControllerContext(LightingEngine engine, ControllerCommandServer commandServer)
    {
        this.engine = engine;
        this.commandServer = commandServer;
        commandServer.CommandReceived += OnCommandReceived;
        engine.BlackoutIdleExpired += OnBlackoutIdleExpired;
        shutdownTimer = new System.Windows.Forms.Timer { Interval = 50 };
        shutdownTimer.Tick += OnShutdownTimerTick;
        shutdownTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref disposed, 1) == 0)
        {
            shutdownTimer.Stop();
            shutdownTimer.Tick -= OnShutdownTimerTick;
            shutdownTimer.Dispose();
            commandServer.CommandReceived -= OnCommandReceived;
            engine.BlackoutIdleExpired -= OnBlackoutIdleExpired;
            commandServer.Dispose();
            engine.Dispose();
        }
        base.Dispose(disposing);
    }

    private void OnCommandReceived(string[] args)
    {
        if (ControllerCommandLine.IsShutdown(args))
        {
            if (Interlocked.Exchange(ref shutdownStarted, 1) == 0)
            {
                ControllerLog.Write("Shutdown requested.");
                _ = PrepareShutdownAsync(true);
            }
            return;
        }

        _ = engine.ApplyArgumentsAsync(args);
    }

    private void OnBlackoutIdleExpired()
    {
        if (Interlocked.Exchange(ref shutdownStarted, 1) == 0)
        {
            _ = PrepareShutdownAsync(false);
        }
    }

    private async Task PrepareShutdownAsync(bool applyBlackout)
    {
        try
        {
            if (applyBlackout)
            {
                await engine.ApplyArgumentsAsync([]);
            }
            await Task.Delay(200);
        }
        finally
        {
            Volatile.Write(ref shutdownReady, 1);
        }
    }

    private void OnShutdownTimerTick(object? sender, EventArgs eventArgs)
    {
        if (Volatile.Read(ref shutdownReady) == 0)
        {
            return;
        }

        shutdownTimer.Stop();
        ExitThread();
    }
}
