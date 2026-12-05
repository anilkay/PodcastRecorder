using NAudio.Wave;

namespace PodcastRecorder.Audio.Editing;

/// <summary>
/// A source with some stretches turned down (breaths made quieter). The gain moves over
/// <see cref="Ramp"/> at each edge, inside the stretch, so the words around it are never touched
/// and there is no click. Times are counted from <paramref name="startsAt"/>, the point of the
/// recording the source begins at, so a clip read from the middle of a file lines up.
/// </summary>
public sealed class ReducedFile(ISampleProvider source, IReadOnlyList<GainRange> ranges, TimeSpan startsAt = default) : ISampleProvider
{
    public static TimeSpan Ramp { get; } = TimeSpan.FromMilliseconds(15);

    private readonly (long Start, long End, long Ramp, float Gain)[] _ranges = ranges
        .OrderBy(r => r.Start)
        .Select(r =>
        {
            int rate = source.WaveFormat.SampleRate;
            long start = CutList.ToFrame(r.Start - startsAt, rate);
            long end = CutList.ToFrame(r.End - startsAt, rate);
            long ramp = Math.Min(CutList.ToFrame(Ramp, rate), (end - start) / 2);
            return (start, end, ramp, (float)Math.Pow(10, r.GainDb / 20));
        })
        .Where(r => r.end > r.start)
        .ToArray();

    private readonly int _channels = source.WaveFormat.Channels;
    private long _position;
    private int _next;

    public WaveFormat WaveFormat => source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int read = source.Read(buffer, offset, count);
        int frames = read / _channels;
        long first = _position;
        _position += frames;
        for (int f = 0; f < frames && _next < _ranges.Length; f++)
        {
            long position = first + f;
            while (_next < _ranges.Length && position >= _ranges[_next].End) _next++;
            if (_next >= _ranges.Length) break;
            var (start, end, ramp, gain) = _ranges[_next];
            if (position < start) continue;

            float g = Gain(position - start, end - start, ramp, gain);
            for (int c = 0; c < _channels; c++) buffer[offset + f * _channels + c] *= g;
        }

        return read;
    }

    /// <summary>The gain <paramref name="k"/> frames into a range <paramref name="length"/> frames long.</summary>
    internal static float Gain(long k, long length, long ramp, float gain)
    {
        double into = Math.Min(k + 0.5, length - k - 0.5);
        if (ramp <= 0 || into >= ramp) return gain;
        // Raised cosine from 1 down to the gain.
        double shape = 0.5 - 0.5 * Math.Cos(Math.PI * Math.Max(0, into) / ramp);
        return (float)(1 + (gain - 1) * shape);
    }
}
