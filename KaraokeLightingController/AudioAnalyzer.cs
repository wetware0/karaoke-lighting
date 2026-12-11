using System.Buffers.Binary;
using System.Diagnostics;

namespace KaraokeLightingController;

public static class AudioAnalyzer
{
    private const int SampleRate = 8000;
    private const int WindowMilliseconds = 50;
    private const int SamplesPerWindow = SampleRate * WindowMilliseconds / 1000;

    public static async Task<PreparedAudioAnalysis> AnalyzeAsync(
        string audioFile,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(audioFile))
        {
            throw new FileNotFoundException("The audio file was not found.", audioFile);
        }

        byte[] pcm = await DecodeMonoPcmAsync(audioFile, cancellationToken);
        float[] rawEnergy = CalculateWindowEnergy(pcm);
        float[] normalized = Normalize(rawEnergy);
        long[] beats = FindBeats(normalized);
        long[] downbeats = beats.Where((_, index) => index % 4 == 0).ToArray();
        return new PreparedAudioAnalysis(WindowMilliseconds, normalized, beats, downbeats);
    }

    private static async Task<byte[]> DecodeMonoPcmAsync(
        string audioFile,
        CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = "ffmpeg",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-v");
        startInfo.ArgumentList.Add("error");
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(audioFile);
        startInfo.ArgumentList.Add("-vn");
        startInfo.ArgumentList.Add("-ac");
        startInfo.ArgumentList.Add("1");
        startInfo.ArgumentList.Add("-ar");
        startInfo.ArgumentList.Add(SampleRate.ToString());
        startInfo.ArgumentList.Add("-f");
        startInfo.ArgumentList.Add("s16le");
        startInfo.ArgumentList.Add("pipe:1");

        using Process process = new() { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException(
                "FFmpeg is required to prepare light shows. Install it and make sure ffmpeg.exe is on PATH.",
                exception);
        }

        Task<string> errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        using MemoryStream output = new();
        await process.StandardOutput.BaseStream.CopyToAsync(output, cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        string error = await errorTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"FFmpeg could not decode the audio file: {error.Trim()}");
        }

        return output.ToArray();
    }

    private static float[] CalculateWindowEnergy(byte[] pcm)
    {
        int sampleCount = pcm.Length / 2;
        int windowCount = (sampleCount + SamplesPerWindow - 1) / SamplesPerWindow;
        float[] result = new float[windowCount];
        for (int window = 0; window < windowCount; window++)
        {
            int firstSample = window * SamplesPerWindow;
            int lastSample = Math.Min(sampleCount, firstSample + SamplesPerWindow);
            double sumSquares = 0;
            for (int sample = firstSample; sample < lastSample; sample++)
            {
                short value = BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(sample * 2, 2));
                double scaled = value / 32768D;
                sumSquares += scaled * scaled;
            }

            int count = Math.Max(1, lastSample - firstSample);
            result[window] = (float)Math.Sqrt(sumSquares / count);
        }
        return result;
    }

    internal static float[] Normalize(float[] energy)
    {
        if (energy.Length == 0)
        {
            return [];
        }

        float[] sorted = [.. energy.Order()];
        float floor = sorted[(int)Math.Floor((sorted.Length - 1) * 0.15)];
        float ceiling = sorted[(int)Math.Floor((sorted.Length - 1) * 0.95)];
        float range = Math.Max(0.0001F, ceiling - floor);
        float[] normalized = new float[energy.Length];
        float smoothed = 0;
        for (int index = 0; index < energy.Length; index++)
        {
            float current = Math.Clamp((energy[index] - floor) / range, 0F, 1F);
            smoothed = index == 0 ? current : (smoothed * 0.72F) + (current * 0.28F);
            normalized[index] = MathF.Sqrt(smoothed);
        }
        return normalized;
    }

    internal static long[] FindBeats(float[] energy)
    {
        List<long> beats = [];
        int minimumGap = 300 / WindowMilliseconds;
        int history = 1000 / WindowMilliseconds;
        int lastBeat = -minimumGap;

        for (int index = 1; index < energy.Length - 1; index++)
        {
            int historyStart = Math.Max(0, index - history);
            float localAverage = 0;
            for (int sample = historyStart; sample < index; sample++)
            {
                localAverage += energy[sample];
            }
            localAverage /= Math.Max(1, index - historyStart);

            bool localPeak = energy[index] >= energy[index - 1] && energy[index] > energy[index + 1];
            bool strongEnough = energy[index] >= 0.58F && energy[index] >= localAverage + 0.08F;
            if (localPeak && strongEnough && index - lastBeat >= minimumGap)
            {
                beats.Add(index * WindowMilliseconds);
                lastBeat = index;
            }
        }

        return [.. beats];
    }
}
