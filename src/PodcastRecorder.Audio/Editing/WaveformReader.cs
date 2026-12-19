using NAudio.Wave;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

/// <summary>The peak envelope of a recording, in buckets of equal time, and its exact length.</summary>
public sealed record AudioWaveform(TimeSpan Length, IReadOnlyList<float> Peaks);

/// <summary>Reads the peak envelope of an audio file for the waveform view.</summary>
public static class WaveformReader
{
    public const int DefaultBuckets = 1000;

    public static Task<AudioWaveform> LoadAsync(string path, int buckets = DefaultBuckets, CancellationToken cancellationToken = default)
    {
        if (buckets < 1) throw new ArgumentOutOfRangeException(nameof(buckets));
        return Task.Run(() => Load(path, buckets, cancellationToken), cancellationToken);
    }

    internal static AudioWaveform Load(string path, int buckets, CancellationToken cancellationToken)
    {
        using var reader = AudioFiles.Open(path);
        var source = FormatConversion.ToMixFormat(reader.ToSampleProvider());
        int channels = source.WaveFormat.Channels;
        int rate = source.WaveFormat.SampleRate;
        long totalFrames = (long)Math.Round(reader.TotalTime.TotalSeconds * rate);
        if (totalFrames <= 0) return new AudioWaveform(reader.TotalTime, new float[buckets]);

        var peaks = new float[buckets];
        var buffer = new float[8192 * channels];
        long frame = 0;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int frames = read / channels;
            for (int f = 0; f < frames && frame < totalFrames; f++, frame++)
            {
                float peak = 0;
                for (int c = 0; c < channels; c++)
                {
                    float value = Math.Abs(buffer[f * channels + c]);
                    if (value > peak) peak = value;
                }

                int bucket = (int)Math.Min(buckets - 1, frame * buckets / totalFrames);
                if (peak > peaks[bucket]) peaks[bucket] = peak;
            }
        }

        return new AudioWaveform(reader.TotalTime, peaks);
    }
}
