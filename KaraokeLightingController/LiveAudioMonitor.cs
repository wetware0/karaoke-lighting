using System.Buffers;
using System.Buffers.Binary;
using NAudio.Wave;

namespace KaraokeLightingController;

public sealed class LiveAudioMonitor : IDisposable
{
    private readonly object sync = new();
    private WasapiLoopbackCapture? capture;
    private LiveAudioFeatureDetector? detector;
    private string state = "off";

    public string State
    {
        get
        {
            lock (sync)
            {
                return state;
            }
        }
    }

    public LiveAudioSnapshot Current => detector?.Current ?? LiveAudioSnapshot.Silent;

    public bool TryStart()
    {
        Stop();

        try
        {
#pragma warning disable CS0618
            WasapiLoopbackCapture startedCapture = new();
#pragma warning restore CS0618
            LiveAudioFeatureDetector startedDetector = new(startedCapture.WaveFormat.SampleRate);
            startedCapture.DataAvailable += OnDataAvailable;
            startedCapture.RecordingStopped += OnRecordingStopped;
            capture = startedCapture;
            detector = startedDetector;
            SetState($"waiting for audio, {startedCapture.WaveFormat.SampleRate / 1000F:0.#} kHz");
            startedCapture.StartRecording();
            return true;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            Stop();
            SetState($"unavailable: {exception.Message}");
            return false;
        }
    }

    public void Stop()
    {
        WasapiLoopbackCapture? previous = capture;
        capture = null;
        detector = null;
        if (previous is not null)
        {
            previous.DataAvailable -= OnDataAvailable;
            previous.RecordingStopped -= OnRecordingStopped;
            try
            {
                previous.StopRecording();
            }
            catch (InvalidOperationException)
            {
            }
            previous.Dispose();
        }
        SetState("off");
    }

    public void Dispose() => Stop();

    private void OnDataAvailable(object? sender, WaveInEventArgs eventArgs)
    {
        WasapiLoopbackCapture? activeCapture = capture;
        LiveAudioFeatureDetector? activeDetector = detector;
        if (activeCapture is null ||
            activeDetector is null ||
            !ReferenceEquals(sender, activeCapture) ||
            eventArgs.BytesRecorded <= 0)
        {
            return;
        }

        int frames = eventArgs.BytesRecorded / activeCapture.WaveFormat.BlockAlign;
        float[] rented = ArrayPool<float>.Shared.Rent(frames);
        try
        {
            int decoded = DecodeMono(
                eventArgs.Buffer.AsSpan(0, eventArgs.BytesRecorded),
                activeCapture.WaveFormat,
                rented.AsSpan(0, frames));
            activeDetector.Feed(rented.AsSpan(0, decoded));
            SetState("active");
        }
        finally
        {
            ArrayPool<float>.Shared.Return(rented);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs eventArgs)
    {
        if (eventArgs.Exception is not null)
        {
            SetState($"stopped: {eventArgs.Exception.Message}");
        }
    }

    internal static int DecodeMono(ReadOnlySpan<byte> source, WaveFormat format, Span<float> destination)
    {
        int bytesPerSample = format.BitsPerSample / 8;
        int frames = Math.Min(destination.Length, source.Length / format.BlockAlign);
        bool floatingPoint = format.Encoding == WaveFormatEncoding.IeeeFloat ||
            format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32;

        for (int frame = 0; frame < frames; frame++)
        {
            int frameOffset = frame * format.BlockAlign;
            float total = 0;
            for (int channel = 0; channel < format.Channels; channel++)
            {
                int offset = frameOffset + (channel * bytesPerSample);
                total += floatingPoint
                    ? BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(source.Slice(offset, 4)))
                    : ReadPcmSample(source, offset, format.BitsPerSample);
            }
            destination[frame] = Math.Clamp(total / format.Channels, -1F, 1F);
        }

        return frames;
    }

    private static float ReadPcmSample(ReadOnlySpan<byte> source, int offset, int bitsPerSample)
    {
        return bitsPerSample switch
        {
            16 => BinaryPrimitives.ReadInt16LittleEndian(source.Slice(offset, 2)) / 32768F,
            24 => ReadInt24(source, offset) / 8388608F,
            32 => BinaryPrimitives.ReadInt32LittleEndian(source.Slice(offset, 4)) / 2147483648F,
            _ => throw new NotSupportedException($"Live audio format uses unsupported {bitsPerSample}-bit samples.")
        };
    }

    private static int ReadInt24(ReadOnlySpan<byte> source, int offset)
    {
        int value = source[offset] | (source[offset + 1] << 8) | (source[offset + 2] << 16);
        return (value & 0x800000) == 0 ? value : value | unchecked((int)0xFF000000);
    }

    private void SetState(string value)
    {
        lock (sync)
        {
            state = value;
        }
    }
}
