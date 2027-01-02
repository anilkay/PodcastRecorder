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
        int bucket = 0;
        long nextBucket = NextBucketStart(bucket, buckets, totalFrames);
        float bucketPeak = 0;
        int read;
        while (frame < totalFrames && (read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int frames = (int)Math.Min(read / channels, totalFrames - frame);
            for (int f = 0; f < frames; f++, frame++)
            {
                // Same as bucket = frame * buckets / totalFrames, without a 64-bit division per frame.
                while (frame >= nextBucket && bucket < buckets - 1)
                {
                    peaks[bucket] = bucketPeak;
                    bucketPeak = 0;
                    nextBucket = NextBucketStart(++bucket, buckets, totalFrames);
                }

                int at = f * channels;
                for (int c = 0; c < channels; c++)
                {
                    float value = Math.Abs(buffer[at + c]);
                    if (value > bucketPeak) bucketPeak = value;
                }
            }
        }

        peaks[bucket] = bucketPeak;
        return new AudioWaveform(reader.TotalTime, peaks);
    }

    /// <summary>The first frame of bucket <paramref name="bucket"/> + 1: the smallest f with f * buckets / total > bucket.</summary>
    private static long NextBucketStart(int bucket, int buckets, long totalFrames) =>
        ((bucket + 1) * totalFrames + buckets - 1) / buckets;
}
