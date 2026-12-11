using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace KaraokeLightingController;

public sealed record FtdiDeviceInfo(string SerialNumber, string Description, uint LocationId);

public sealed class FtdiDmxTransport : IDmxTransport
{
    private const int FramesPerSecond = 30;
    private const int BreakMicroseconds = 120;
    private const int MarkAfterBreakMicroseconds = 16;

    private readonly string serialNumber;
    private readonly int staleTimeoutMilliseconds;
    private readonly DmxFrameBuffer frames;
    private readonly ManualResetEventSlim stopping = new(false);
    private readonly Thread worker;
    private readonly object stateSync = new();
    private IntPtr handle;
    private string state = "starting";
    private Exception? workerFailure;
    private bool disposed;
    private long framesSent;
    private long watchdogTrips;

    public FtdiDmxTransport(string serialNumber, int staleTimeoutMilliseconds)
    {
        if (string.IsNullOrWhiteSpace(serialNumber))
        {
            throw new ArgumentException("An FTDI serial number is required.", nameof(serialNumber));
        }
        if (staleTimeoutMilliseconds < 250)
        {
            throw new ArgumentOutOfRangeException(
                nameof(staleTimeoutMilliseconds),
                "The stale-state timeout must be at least 250 milliseconds.");
        }

        this.serialNumber = serialNumber.Trim();
        this.staleTimeoutMilliseconds = staleTimeoutMilliseconds;
        frames = new DmxFrameBuffer(RigDmxMapper.Blackout(), Stopwatch.GetTimestamp());

        try
        {
            OpenAndConfigure();
        }
        catch (DllNotFoundException exception)
        {
            throw new DmxTransportException(
                "The FTDI D2XX driver is not installed. Expected ftd2xx.dll.",
                exception);
        }
        catch (BadImageFormatException exception)
        {
            throw new DmxTransportException(
                "The installed FTDI D2XX driver does not match the controller architecture.",
                exception);
        }

        worker = new Thread(WorkerMain)
        {
            IsBackground = true,
            Name = "FTDI Open DMX output",
            Priority = ThreadPriority.AboveNormal
        };
        SetState("active");
        worker.Start();
    }

    public string Description => $"FTDI Open DMX {serialNumber}, 30 fps";
    public long FramesSent => Interlocked.Read(ref framesSent);
    public long WatchdogTrips => Interlocked.Read(ref watchdogTrips);

    public string State
    {
        get
        {
            lock (stateSync)
            {
                return state;
            }
        }
    }

    public static IReadOnlyList<FtdiDeviceInfo> FindDevices()
    {
        Ensure(FtdiNative.FT_CreateDeviceInfoList(out uint count), "enumerate FTDI devices");
        List<FtdiDeviceInfo> devices = new((int)count);
        for (uint index = 0; index < count; index++)
        {
            StringBuilder serial = new(32);
            StringBuilder description = new(128);
            Ensure(
                FtdiNative.FT_GetDeviceInfoDetail(
                    index,
                    out _,
                    out _,
                    out _,
                    out uint locationId,
                    serial,
                    description,
                    out _),
                $"read FTDI device {index}");
            devices.Add(new FtdiDeviceInfo(serial.ToString(), description.ToString(), locationId));
        }
        return devices;
    }

    public void Send(ReadOnlySpan<byte> dmxSlots)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Exception? failure;
        lock (stateSync)
        {
            failure = workerFailure;
        }
        if (failure is not null)
        {
            throw new DmxTransportException($"FTDI DMX output stopped: {failure.Message}", failure);
        }

        frames.Submit(dmxSlots, Stopwatch.GetTimestamp());
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        stopping.Set();
        if (!worker.Join(TimeSpan.FromSeconds(3)))
        {
            SetState("shutdown timed out");
        }
        stopping.Dispose();
    }

    private void OpenAndConfigure()
    {
        IReadOnlyList<FtdiDeviceInfo> devices = FindDevices();
        if (!devices.Any(device =>
            device.SerialNumber.Equals(serialNumber, StringComparison.OrdinalIgnoreCase)))
        {
            string found = devices.Count == 0
                ? "none"
                : string.Join(", ", devices.Select(device => $"{device.SerialNumber} ({device.Description})"));
            throw new DmxTransportException(
                $"FTDI device '{serialNumber}' was not found. Connected FTDI devices: {found}.");
        }

        Ensure(
            FtdiNative.FT_OpenEx(serialNumber, FtdiNative.OpenBySerialNumber, out handle),
            $"open FTDI device '{serialNumber}'. Close QLC+ or any other program using the cable");
        try
        {
            Ensure(FtdiNative.FT_ResetDevice(handle), "reset FTDI device");
            Ensure(FtdiNative.FT_SetUSBParameters(handle, 4096, 4096), "set FTDI USB buffers");
            Ensure(FtdiNative.FT_SetChars(handle, 0, 0, 0, 0), "disable FTDI event characters");
            Ensure(FtdiNative.FT_SetTimeouts(handle, 1000, 1000), "set FTDI timeouts");
            Ensure(FtdiNative.FT_SetLatencyTimer(handle, 2), "set FTDI latency timer");
            Ensure(FtdiNative.FT_SetFlowControl(handle, 0, 0, 0), "disable FTDI flow control");
            Ensure(FtdiNative.FT_SetBaudRate(handle, 250000), "set DMX baud rate");
            Ensure(FtdiNative.FT_SetDataCharacteristics(handle, 8, 2, 0), "set DMX 8N2 framing");
            Ensure(FtdiNative.FT_Purge(handle, 3), "purge FTDI buffers");
        }
        catch
        {
            FtdiNative.FT_Close(handle);
            handle = IntPtr.Zero;
            throw;
        }
    }

    private void WorkerMain()
    {
        byte[] slots = new byte[RigDmxMapper.DmxSlotCount];
        byte[] packet = new byte[RigDmxMapper.DmxSlotCount + 1];
        long frameTicks = Stopwatch.Frequency / FramesPerSecond;
        long nextFrameAt = Stopwatch.GetTimestamp();
        bool watchdogWasActive = false;

        try
        {
            while (!stopping.IsSet)
            {
                long now = Stopwatch.GetTimestamp();
                frames.CopySnapshot(slots, now, staleTimeoutMilliseconds, out bool watchdogActive);
                if (watchdogActive && !watchdogWasActive)
                {
                    Interlocked.Increment(ref watchdogTrips);
                }
                watchdogWasActive = watchdogActive;
                SetState(watchdogActive ? "watchdog blackout" : "active");

                WriteFrame(slots, packet);
                Interlocked.Increment(ref framesSent);

                nextFrameAt += frameTicks;
                WaitUntil(nextFrameAt);
                if (Stopwatch.GetTimestamp() - nextFrameAt > frameTicks * 2)
                {
                    nextFrameAt = Stopwatch.GetTimestamp();
                }
            }
        }
        catch (Exception exception)
        {
            lock (stateSync)
            {
                workerFailure = exception;
                state = $"failed: {exception.Message}";
            }
        }
        finally
        {
            try
            {
                byte[] blackout = RigDmxMapper.Blackout();
                for (int count = 0; count < 3; count++)
                {
                    WriteFrame(blackout, packet);
                }
            }
            catch
            {
            }

            if (handle != IntPtr.Zero)
            {
                FtdiNative.FT_Close(handle);
                handle = IntPtr.Zero;
            }
        }
    }

    private void WriteFrame(byte[] slots, byte[] packet)
    {
        Ensure(FtdiNative.FT_SetBreakOn(handle), "start DMX break");
        SpinDelayMicroseconds(BreakMicroseconds);
        Ensure(FtdiNative.FT_SetBreakOff(handle), "end DMX break");
        SpinDelayMicroseconds(MarkAfterBreakMicroseconds);

        packet[0] = 0;
        Buffer.BlockCopy(slots, 0, packet, 1, slots.Length);
        Ensure(FtdiNative.FT_Write(handle, packet, (uint)packet.Length, out uint written), "write DMX frame");
        if (written != packet.Length)
        {
            throw new DmxTransportException(
                $"FTDI wrote {written} of {packet.Length} bytes in a DMX frame.");
        }
    }

    private void WaitUntil(long target)
    {
        while (!stopping.IsSet)
        {
            long remainingTicks = target - Stopwatch.GetTimestamp();
            if (remainingTicks <= 0)
            {
                return;
            }

            int remainingMilliseconds = (int)(remainingTicks * 1000 / Stopwatch.Frequency);
            if (remainingMilliseconds > 2)
            {
                stopping.Wait(remainingMilliseconds - 1);
            }
            else
            {
                Thread.SpinWait(64);
            }
        }
    }

    private static void SpinDelayMicroseconds(int microseconds)
    {
        long startedAt = Stopwatch.GetTimestamp();
        long durationTicks = (long)Math.Ceiling(microseconds * Stopwatch.Frequency / 1_000_000D);
        while (Stopwatch.GetTimestamp() - startedAt < durationTicks)
        {
            Thread.SpinWait(16);
        }
    }

    private void SetState(string value)
    {
        lock (stateSync)
        {
            if (workerFailure is null)
            {
                state = value;
            }
        }
    }

    private static void Ensure(FtdiStatus status, string operation)
    {
        if (status != FtdiStatus.Ok)
        {
            throw new DmxTransportException($"Could not {operation}. FTDI status: {status}.");
        }
    }

    private enum FtdiStatus : uint
    {
        Ok = 0,
        InvalidHandle = 1,
        DeviceNotFound = 2,
        DeviceNotOpened = 3,
        IoError = 4,
        InsufficientResources = 5,
        InvalidParameter = 6,
        InvalidBaudRate = 7,
        DeviceNotOpenedForErase = 8,
        DeviceNotOpenedForWrite = 9,
        FailedToWriteDevice = 10,
        EepromReadFailed = 11,
        EepromWriteFailed = 12,
        EepromEraseFailed = 13,
        EepromNotPresent = 14,
        EepromNotProgrammed = 15,
        InvalidArgs = 16,
        NotSupported = 17,
        OtherError = 18,
        DeviceListNotReady = 19
    }

    private static class FtdiNative
    {
        public const uint OpenBySerialNumber = 1;

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_CreateDeviceInfoList(out uint deviceCount);

        [DllImport("ftd2xx.dll", CharSet = CharSet.Ansi)]
        public static extern FtdiStatus FT_GetDeviceInfoDetail(
            uint index,
            out uint flags,
            out uint type,
            out uint id,
            out uint locationId,
            StringBuilder serialNumber,
            StringBuilder description,
            out IntPtr handle);

        [DllImport("ftd2xx.dll", CharSet = CharSet.Ansi)]
        public static extern FtdiStatus FT_OpenEx(
            [MarshalAs(UnmanagedType.LPStr)] string argument,
            uint flags,
            out IntPtr handle);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_Close(IntPtr handle);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_ResetDevice(IntPtr handle);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetUSBParameters(IntPtr handle, uint inputSize, uint outputSize);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetChars(
            IntPtr handle,
            byte eventCharacter,
            byte eventCharacterEnabled,
            byte errorCharacter,
            byte errorCharacterEnabled);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetTimeouts(IntPtr handle, uint readTimeout, uint writeTimeout);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetLatencyTimer(IntPtr handle, byte timer);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetFlowControl(
            IntPtr handle,
            ushort flowControl,
            byte xon,
            byte xoff);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetBaudRate(IntPtr handle, uint baudRate);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetDataCharacteristics(
            IntPtr handle,
            byte wordLength,
            byte stopBits,
            byte parity);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_Purge(IntPtr handle, uint mask);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetBreakOn(IntPtr handle);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_SetBreakOff(IntPtr handle);

        [DllImport("ftd2xx.dll")]
        public static extern FtdiStatus FT_Write(
            IntPtr handle,
            byte[] buffer,
            uint bytesToWrite,
            out uint bytesWritten);
    }
}
