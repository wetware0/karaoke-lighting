using System.Diagnostics;

namespace KaraokeLightingController;

internal sealed class DmxFrameBuffer
{
    private readonly object sync = new();
    private readonly byte[] blackout;
    private byte[] latest;
    private long updatedAt;
    private bool watchdogActive;

    public DmxFrameBuffer(byte[] blackout, long now)
    {
        ArgumentNullException.ThrowIfNull(blackout);
        this.blackout = (byte[])blackout.Clone();
        latest = (byte[])blackout.Clone();
        updatedAt = now;
    }

    public void Submit(ReadOnlySpan<byte> frame, long now)
    {
        if (frame.Length != RigDmxMapper.DmxSlotCount)
        {
            throw new ArgumentException(
                $"A DMX frame must contain {RigDmxMapper.DmxSlotCount} slots.",
                nameof(frame));
        }

        lock (sync)
        {
            frame.CopyTo(latest);
            updatedAt = now;
            watchdogActive = false;
        }
    }

    public byte[] Snapshot(long now, int staleTimeoutMilliseconds, out bool watchdogTripped)
    {
        byte[] snapshot = new byte[RigDmxMapper.DmxSlotCount];
        CopySnapshot(snapshot, now, staleTimeoutMilliseconds, out watchdogTripped);
        return snapshot;
    }

    public void CopySnapshot(
        Span<byte> destination,
        long now,
        int staleTimeoutMilliseconds,
        out bool watchdogTripped)
    {
        if (destination.Length < RigDmxMapper.DmxSlotCount)
        {
            throw new ArgumentException(
                $"The destination must hold {RigDmxMapper.DmxSlotCount} DMX slots.",
                nameof(destination));
        }

        lock (sync)
        {
            long staleTicks = (long)Math.Round(
                staleTimeoutMilliseconds * Stopwatch.Frequency / 1000D);
            if (now - updatedAt >= staleTicks)
            {
                latest = (byte[])blackout.Clone();
                watchdogActive = true;
            }

            watchdogTripped = watchdogActive;
            latest.CopyTo(destination);
        }
    }
}
