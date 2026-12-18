namespace PodcastRecorder.Audio.Masking;

/// <summary>How a masked voice sounds.</summary>
public enum VoiceMaskStyle
{
    /// <summary>Lower and darker: pitch and formants about five semitones down, like an anonymous interview.</summary>
    Deep,

    /// <summary>Higher and thinner: pitch and formants about five semitones up.</summary>
    High,

    /// <summary>A monotone robot (a channel vocoder): no pitch of the speaker is left, only the words.</summary>
    Robot,
}

/// <summary>
/// Disguises a voice so the speaker cannot be recognised while every word stays clear. Deep and
/// High move pitch and formants together (a two-tap delay-line pitch shifter); Robot keeps only the
/// spectral envelope of the speech (a 20-band channel vocoder on a fixed-pitch buzz, its formants
/// moved down). Switching it on or off, or to another style, cross-fades, so nothing clicks; while
/// it is on, the unmasked voice is never passed through, not even during a style change.
/// </summary>
/// <remarks>Interleaved samples; <see cref="Process"/> runs on the audio thread, the properties may be set from any thread.</remarks>
public sealed class VoiceMasker
{
    /// <summary>Deep: about five semitones down.</summary>
    public const double DeepRatio = 0.75;

    /// <summary>High: about five semitones up.</summary>
    public const double HighRatio = 1.335;

    /// <summary>Length of one pitch-shifter grain (50 ms).</summary>
    private const int Window = 2400;

    /// <summary>The shortest delay a tap reads at; keeps the interpolation behind the write position.</summary>
    private const int MinDelay = 32;

    private const int BufferLength = 4096;

    /// <summary>On/off and style changes cross-fade over 20 ms.</summary>
    private const int FadeFrames = AudioFormat.SampleRate / 50;

    private readonly int _channels;
    private readonly float[][] _delay;
    private readonly PitchShifter _deep = new(DeepRatio);
    private readonly PitchShifter _high = new(HighRatio);
    private readonly float[] _frame;
    private Vocoder? _vocoder;
    private int _write;

    private volatile bool _enabled;
    private volatile int _requestedStyle;
    private VoiceMaskStyle _activeStyle;
    private VoiceMaskStyle _fromStyle;
    private int _styleFadeLeft;
    private float _mix;

    public VoiceMasker(int channels, VoiceMaskStyle style = VoiceMaskStyle.Deep, bool enabled = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, 1);
        _channels = channels;
        _delay = new float[channels][];
        for (int c = 0; c < channels; c++) _delay[c] = new float[BufferLength];
        _frame = new float[channels];
        _activeStyle = _fromStyle = style;
        _requestedStyle = (int)style;
        _enabled = enabled;
        _mix = enabled ? 1 : 0;
    }

    /// <summary>Whether the voice is masked. Off, the audio passes through untouched and on time.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public VoiceMaskStyle Style
    {
        get => (VoiceMaskStyle)_requestedStyle;
        set => _requestedStyle = (int)value;
    }

    /// <summary>How far, on average, <paramref name="style"/> runs behind its input, in frames.</summary>
    public static int LatencyFrames(VoiceMaskStyle style) => style == VoiceMaskStyle.Robot ? 0 : MinDelay + Window / 2;

    /// <summary>Masks <paramref name="input"/> into <paramref name="output"/> (the same length; they may be the same buffer).</summary>
    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        if (output.Length < input.Length) throw new ArgumentException("The output is shorter than the input.", nameof(output));

        UpdateRequestedStyle();
        float target = _enabled ? 1 : 0;
        int frames = input.Length / _channels;
        for (int f = 0, i = 0; f < frames; f++, i += _channels)
        {
            StoreDelay(input, i);
            AdvanceMix(target);
            if (_mix <= 0f) WriteDry(output, i);
            else WriteMasked(output, i);
            _write = (_write + 1) & (BufferLength - 1);
        }
    }

    private void UpdateRequestedStyle()
    {
        var requested = (VoiceMaskStyle)_requestedStyle;
        if (requested == _activeStyle) return;
        _fromStyle = _activeStyle;
        _activeStyle = requested;
        _styleFadeLeft = _mix > 0 ? FadeFrames : 0;
    }

    private void StoreDelay(ReadOnlySpan<float> input, int i)
    {
        for (int c = 0; c < _channels; c++)
        {
            _frame[c] = input[i + c];
            _delay[c][_write] = _frame[c];
        }
    }

    private void AdvanceMix(float target)
    {
        if (target > _mix) _mix = Math.Min(target, _mix + 1f / FadeFrames);
        else if (target < _mix) _mix = Math.Max(target, _mix - 1f / FadeFrames);
    }

    private void WriteDry(Span<float> output, int i)
    {
        for (int c = 0; c < _channels; c++) output[i + c] = _frame[c];
    }

    private void WriteMasked(Span<float> output, int i)
    {
        float styleWeight = _styleFadeLeft > 0 ? 1 - (float)_styleFadeLeft / FadeFrames : 1;
        bool fading = _styleFadeLeft > 0;
        Begin(_activeStyle);
        if (fading && _fromStyle != _activeStyle) Begin(_fromStyle);

        for (int c = 0; c < _channels; c++)
        {
            float wet = Wet(_activeStyle, c);
            if (fading && _fromStyle != _activeStyle) wet = wet * styleWeight + Wet(_fromStyle, c) * (1 - styleWeight);
            output[i + c] = Math.Clamp(_frame[c] * (1 - _mix) + wet * _mix, -1f, 1f);
        }

        Advance(_activeStyle);
        if (fading && _fromStyle != _activeStyle) Advance(_fromStyle);
        if (_styleFadeLeft > 0) _styleFadeLeft--;
    }

    private void Begin(VoiceMaskStyle style)
    {
        if (style == VoiceMaskStyle.Robot) (_vocoder ??= new Vocoder(_channels)).BeginFrame();
    }

    private float Wet(VoiceMaskStyle style, int channel) => style switch
    {
        VoiceMaskStyle.Robot => _vocoder?.Process(channel, _frame[channel]) ?? 0f,
        VoiceMaskStyle.High => _high.Read(_delay[channel], _write),
        _ => _deep.Read(_delay[channel], _write),
    };

    private void Advance(VoiceMaskStyle style)
    {
        if (style == VoiceMaskStyle.High) _high.Advance();
        else if (style == VoiceMaskStyle.Deep) _deep.Advance();
    }

    /// <summary>
    /// Reads the delay line through two taps whose delays sweep at the rate that plays the audio
    /// back <c>ratio</c> times faster; each tap fades out where it jumps back, the other fades in.
    /// </summary>
    private sealed class PitchShifter(double ratio)
    {
        private readonly double _step = (1 - ratio) / Window;
        private double _phase;

        public float Read(float[] delay, int write)
        {
            double p = _phase;
            double q = p + 0.5 < 1 ? p + 0.5 : p - 0.5;
            double gain = Math.Sin(Math.PI * p);
            gain *= gain;
            return (float)(Tap(delay, write, MinDelay + p * Window) * gain + Tap(delay, write, MinDelay + q * Window) * (1 - gain));
        }

        public void Advance()
        {
            _phase += _step;
            if (_phase >= 1) _phase -= 1;
            else if (_phase < 0) _phase += 1;
        }

        /// <summary>The sample <paramref name="delay"/> frames back, by cubic (Hermite) interpolation.</summary>
        private static double Tap(float[] buffer, int write, double delay)
        {
            double position = write - delay;
            int index = (int)Math.Floor(position);
            double t = position - index;
            const int mask = BufferLength - 1;
            double ym1 = buffer[(index - 1) & mask], y0 = buffer[index & mask];
            double y1 = buffer[(index + 1) & mask], y2 = buffer[(index + 2) & mask];
            double c1 = 0.5 * (y1 - ym1);
            double c2 = ym1 - 2.5 * y0 + 2 * y1 - 0.5 * y2;
            double c3 = 0.5 * (y2 - ym1) + 1.5 * (y0 - y1);
            return ((c3 * t + c2) * t + c1) * t + y0;
        }
    }

    /// <summary>
    /// A channel vocoder: the speech's level in each band shapes the same band of a steady buzz
    /// (noise in the highest bands, for s and ş). The buzz bands sit lower than the speech bands,
    /// which moves the formants down as well.
    /// </summary>
    private sealed class Vocoder
    {
        private const int Bands = 28;
        private const double LowHz = 150;
        private const double HighHz = 7000;
        private const double CarrierHz = 105;
        private const double FormantShift = 0.86;
        private const double NoiseFromHz = 3800;
        private const float Makeup = 0.6f;

        private readonly Biquad[][] _analysis;
        private readonly float[][] _speechEnvelope;
        private readonly Biquad[] _synthesis = new Biquad[Bands];
        private readonly float[] _carrierEnvelope = new float[Bands];
        private readonly float[] _carrierBand = new float[Bands];
        private readonly bool[] _noisy = new bool[Bands];
        private readonly float _attack = Coefficient(0.004);
        private readonly float _release = Coefficient(0.025);
        private double _sawPhase;
        private uint _noise = 0x9E3779B9;

        public Vocoder(int channels)
        {
            double q = BandQ();
            _analysis = new Biquad[channels][];
            _speechEnvelope = new float[channels][];
            for (int c = 0; c < channels; c++)
            {
                _analysis[c] = new Biquad[Bands];
                _speechEnvelope[c] = new float[Bands];
            }

            for (int b = 0; b < Bands; b++)
            {
                double hz = LowHz * Math.Pow(HighHz / LowHz, b / (double)(Bands - 1));
                for (int c = 0; c < channels; c++) _analysis[c][b] = Biquad.BandPass(hz, q);
                double shifted = hz * FormantShift;
                _synthesis[b] = Biquad.BandPass(shifted, q);
                _noisy[b] = shifted >= NoiseFromHz;
            }
        }

        /// <summary>Makes the buzz for one frame and splits it into bands, shared by every channel.</summary>
        public void BeginFrame()
        {
            double dt = CarrierHz / AudioFormat.SampleRate;
            double saw = 2 * _sawPhase - 1 - PolyBlep(_sawPhase, dt);
            _sawPhase += dt;
            if (_sawPhase >= 1) _sawPhase -= 1;

            _noise ^= _noise << 13;
            _noise ^= _noise >> 17;
            _noise ^= _noise << 5;
            float noise = (_noise / (float)uint.MaxValue) * 2 - 1;

            for (int b = 0; b < Bands; b++)
            {
                float source = _noisy[b] ? noise : (float)saw + 0.2f * noise;
                float band = _synthesis[b].Process(source);
                _carrierBand[b] = band;
                Follow(ref _carrierEnvelope[b], Math.Abs(band));
            }
        }

        public float Process(int channel, float sample)
        {
            var filters = _analysis[channel];
            var envelopes = _speechEnvelope[channel];
            float sum = 0;
            for (int b = 0; b < Bands; b++)
            {
                Follow(ref envelopes[b], Math.Abs(filters[b].Process(sample)));
                sum += _carrierBand[b] * envelopes[b] / (_carrierEnvelope[b] + 1e-4f);
            }

            return SoftClip(sum * Makeup);
        }

        /// <summary>Rounds off the buzz's sharp peaks above −6 dBFS instead of letting them clip.</summary>
        private static float SoftClip(float x)
        {
            float a = Math.Abs(x);
            if (a <= 0.5f) return x;
            return Math.Sign(x) * (0.5f + 0.5f * MathF.Tanh((a - 0.5f) / 0.5f));
        }

        private void Follow(ref float envelope, float value) =>
            envelope += (value > envelope ? _attack : _release) * (value - envelope);

        private static float Coefficient(double seconds) => (float)(1 - Math.Exp(-1 / (seconds * AudioFormat.SampleRate)));

        /// <summary>A Q that makes neighbouring bands meet at about −3 dB.</summary>
        private static double BandQ()
        {
            double octaves = Math.Log2(HighHz / LowHz) / (Bands - 1);
            return 1 / (2 * Math.Sinh(Math.Log(2) / 2 * octaves));
        }

        private static double PolyBlep(double t, double dt)
        {
            if (t < dt)
            {
                t /= dt;
                return t + t - t * t - 1;
            }

            if (t > 1 - dt)
            {
                t = (t - 1) / dt;
                return t * t + t + t + 1;
            }

            return 0;
        }
    }

    private struct Biquad
    {
        private float _b0, _b2, _a1, _a2;
        private float _x1, _x2, _y1, _y2;

        /// <summary>A band-pass with 0 dB at its centre (RBJ cookbook).</summary>
        public static Biquad BandPass(double hz, double q)
        {
            double w0 = 2 * Math.PI * hz / AudioFormat.SampleRate;
            double alpha = Math.Sin(w0) / (2 * q);
            double a0 = 1 + alpha;
            return new Biquad
            {
                _b0 = (float)(alpha / a0),
                _b2 = (float)(-alpha / a0),
                _a1 = (float)(-2 * Math.Cos(w0) / a0),
                _a2 = (float)((1 - alpha) / a0),
            };
        }

        public float Process(float x)
        {
            float y = _b0 * x + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            if (Math.Abs(y) < 1e-15f) y = 0; // no denormals in the tails of silence
            _x2 = _x1;
            _x1 = x;
            _y2 = _y1;
            _y1 = y;
            return y;
        }
    }
}
