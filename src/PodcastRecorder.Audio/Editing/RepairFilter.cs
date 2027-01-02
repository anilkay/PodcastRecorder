using NAudio.Wave;

namespace PodcastRecorder.Audio.Editing;

/// <summary>One second-order filter section (RBJ audio EQ cookbook), normalized so a0 = 1.</summary>
internal readonly record struct BiquadCoefficients(double B0, double B1, double B2, double A1, double A2)
{
    private static double W0(double hz) => 2 * Math.PI * hz / AudioFormat.SampleRate;

    public static BiquadCoefficients HighPass(double hz, double q)
    {
        double w0 = W0(hz), cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q);
        double a0 = 1 + alpha;
        return new((1 + cos) / 2 / a0, -(1 + cos) / a0, (1 + cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0);
    }

    public static BiquadCoefficients Notch(double hz, double q)
    {
        double w0 = W0(hz), cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q);
        double a0 = 1 + alpha;
        return new(1 / a0, -2 * cos / a0, 1 / a0, -2 * cos / a0, (1 - alpha) / a0);
    }

    public static BiquadCoefficients Peak(double hz, double q, double gainDb)
    {
        double a = Math.Pow(10, gainDb / 40), w0 = W0(hz), cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * q);
        double a0 = 1 + alpha / a;
        return new((1 + alpha * a) / a0, -2 * cos / a0, (1 - alpha * a) / a0, -2 * cos / a0, (1 - alpha / a) / a0);
    }

    /// <summary>A high shelf with slope 1: full <paramref name="gainDb"/> well above <paramref name="hz"/>, half of it at <paramref name="hz"/>.</summary>
    public static BiquadCoefficients HighShelf(double hz, double gainDb)
    {
        double a = Math.Pow(10, gainDb / 40), w0 = W0(hz), cos = Math.Cos(w0), sin = Math.Sin(w0);
        double alpha = sin / 2 * Math.Sqrt(2); // S = 1
        double root = 2 * Math.Sqrt(a) * alpha;
        double a0 = (a + 1) - (a - 1) * cos + root;
        return new(
            a * ((a + 1) + (a - 1) * cos + root) / a0,
            -2 * a * ((a - 1) + (a + 1) * cos) / a0,
            a * ((a + 1) + (a - 1) * cos - root) / a0,
            2 * ((a - 1) - (a + 1) * cos) / a0,
            ((a + 1) - (a - 1) * cos - root) / a0);
    }

    /// <summary>The filter's gain at <paramref name="hz"/>, in dB.</summary>
    public double ResponseDb(double hz)
    {
        double w = W0(hz);
        var z1 = System.Numerics.Complex.FromPolarCoordinates(1, -w);
        var z2 = z1 * z1;
        var h = (B0 + B1 * z1 + B2 * z2) / (1 + A1 * z1 + A2 * z2);
        return 20 * Math.Log10(h.Magnitude);
    }
}

/// <summary>
/// A source run through a chain of filter sections: the fixes <see cref="VoiceRepair"/> chose
/// (hum notches, a rumble high-pass, a tone correction). State is kept in doubles, so the narrow
/// notches at 50 Hz stay stable and exact.
/// </summary>
internal sealed class RepairFilter : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly BiquadCoefficients[] _stages;
    private readonly int _channels;
    // Per channel and stage: x1, x2, y1, y2.
    private readonly double[] _state;

    public RepairFilter(ISampleProvider source, IReadOnlyList<BiquadCoefficients> stages)
    {
        _source = source;
        _stages = [.. stages];
        _channels = source.WaveFormat.Channels;
        _state = new double[_channels * _stages.Length * 4];
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int read = _source.Read(buffer, offset, count);
        Process(buffer.AsSpan(offset, read));
        return read;
    }

    internal void Process(Span<float> samples)
    {
        int frames = samples.Length / _channels;
        for (int c = 0; c < _channels; c++)
        {
            for (int s = 0; s < _stages.Length; s++)
            {
                var k = _stages[s];
                int at = (c * _stages.Length + s) * 4;
                double x1 = _state[at], x2 = _state[at + 1], y1 = _state[at + 2], y2 = _state[at + 3];
                for (int f = 0; f < frames; f++)
                {
                    int i = f * _channels + c;
                    double x = samples[i];
                    double y = k.B0 * x + k.B1 * x1 + k.B2 * x2 - k.A1 * y1 - k.A2 * y2;
                    if (Math.Abs(y) < 1e-20) y = 0; // no denormals in the tails of silence
                    x2 = x1;
                    x1 = x;
                    y2 = y1;
                    y1 = y;
                    samples[i] = (float)y;
                }

                _state[at] = x1;
                _state[at + 1] = x2;
                _state[at + 2] = y1;
                _state[at + 3] = y2;
            }
        }
    }
}
