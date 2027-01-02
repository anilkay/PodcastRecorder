using NAudio.Dsp;
using NAudio.Wave;

namespace PodcastRecorder.Video;

/// <summary>Follows the sound frame by frame: how strong each band is, for the bars that move with the voice.</summary>
internal sealed class SpectrumAnalyzer
{
    private const int Order = 11;
    private const int Size = 1 << Order;
    private const double LowestHz = 70;
    private const double HighestHz = 9000;

    private readonly ISampleProvider _audio;
    private readonly int _channels;
    private readonly float[] _window = new float[Size];
    private readonly float[] _recent = new float[Size];
    private readonly Complex[] _fft = new Complex[Size];
    private readonly (int From, int To)[] _bins;
    private float[] _buffer = [];
    private long _read;

    public SpectrumAnalyzer(ISampleProvider audio, int bands)
    {
        _audio = audio;
        _channels = audio.WaveFormat.Channels;
        for (int i = 0; i < Size; i++) _window[i] = (float)FastFourierTransform.HannWindow(i, Size);
        double binHz = audio.WaveFormat.SampleRate / (double)Size;
        double top = Math.Min(HighestHz, audio.WaveFormat.SampleRate / 2.0 - binHz);
        _bins = new (int, int)[bands];
        for (int b = 0; b < bands; b++)
        {
            int from = (int)(LowestHz * Math.Pow(top / LowestHz, b / (double)bands) / binHz);
            int to = (int)(LowestHz * Math.Pow(top / LowestHz, (b + 1) / (double)bands) / binHz);
            _bins[b] = (Math.Max(from, 1), Math.Max(to, Math.Max(from, 1)));
        }

        Bands = new float[bands];
    }

    /// <summary>0 (silent) to 1 for each band, falling smoothly.</summary>
    public float[] Bands { get; }

    /// <summary>The overall level, 0 to 1.</summary>
    public float Level { get; private set; }

    /// <summary>Takes in the sound up to <paramref name="time"/>.</summary>
    public void AdvanceTo(TimeSpan time)
    {
        long target = (long)(time.TotalSeconds * _audio.WaveFormat.SampleRate);
        int frames = (int)Math.Max(target - _read, 0);
        if (_buffer.Length < frames * _channels) _buffer = new float[frames * _channels];
        int got = 0;
        while (got < frames * _channels)
        {
            int n = _audio.Read(_buffer, got, frames * _channels - got);
            if (n == 0) break;
            got += n;
        }

        _read = target;
        // Past the end of the sound the bars fall to rest.
        Array.Clear(_buffer, got, frames * _channels - got);
        int keep = Math.Max(Size - frames, 0);
        Array.Copy(_recent, Size - keep, _recent, 0, keep);
        for (int i = Math.Max(frames - Size, 0), o = keep; i < frames; i++, o++)
        {
            float sum = 0;
            for (int c = 0; c < _channels; c++) sum += _buffer[i * _channels + c];
            _recent[o] = sum / _channels;
        }

        for (int i = 0; i < Size; i++) _fft[i] = new Complex { X = _recent[i] * _window[i] };
        FastFourierTransform.FFT(true, Order, _fft);
        float total = 0;
        for (int b = 0; b < Bands.Length; b++)
        {
            double peak = 0;
            for (int k = _bins[b].From; k <= _bins[b].To; k++) peak = Math.Max(peak, _fft[k].X * _fft[k].X + _fft[k].Y * _fft[k].Y);
            // Speech loses about 6 dB an octave upwards; lifting it back keeps the right side alive.
            double db = 10 * Math.Log10(peak + 1e-12) + 18.0 * b / Bands.Length;
            float value = (float)Math.Clamp((db + 72) / 46, 0, 1);
            Bands[b] = value > Bands[b] ? Bands[b] + (value - Bands[b]) * 0.7f : Bands[b] + (value - Bands[b]) * 0.22f;
            total += Bands[b];
        }

        Level = total / Bands.Length;
    }
}
