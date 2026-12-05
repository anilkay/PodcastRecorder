using NAudio.Wave;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.Audio.Tests;

public class VoiceMaskingTests
{
    private const int Rate = AudioFormat.SampleRate;

    [Fact]
    public void Switched_off_it_passes_audio_through_untouched_and_on_time()
    {
        var input = Tone(220, seconds: 0.3);
        var masker = new VoiceMasker(channels: 2);
        var output = ProcessInBlocks(masker, input);
        Assert.Equal(input, output);
    }

    [Theory]
    [InlineData(VoiceMaskStyle.Deep, VoiceMasker.DeepRatio)]
    [InlineData(VoiceMaskStyle.High, VoiceMasker.HighRatio)]
    public void Deep_and_high_move_the_pitch_and_leave_none_of_the_original(VoiceMaskStyle style, double ratio)
    {
        const double hz = 300;
        var input = Tone(hz, seconds: 2);
        var output = ProcessInBlocks(new VoiceMasker(2, style, enabled: true), input);

        var settled = output.AsSpan(Rate * 2 / 2);
        double shifted = Power(settled, hz * ratio);
        double original = Power(settled, hz);
        Assert.True(shifted > original * 20, $"{hz * ratio:0} Hz: {shifted:0.000}, {hz} Hz: {original:0.000}");
        double level = Rms(settled) / Rms(input.AsSpan(Rate));
        Assert.InRange(level, 0.6, 1.4);
    }

    [Fact]
    public void Robot_puts_the_words_on_a_fixed_buzz()
    {
        // A "voice" at 440 Hz, gliding: the output stays on the buzz's harmonics, not on the voice.
        var input = Glide(from: 180, to: 260, seconds: 2);
        var output = ProcessInBlocks(new VoiceMasker(2, VoiceMaskStyle.Robot, enabled: true), input);

        var settled = output.AsSpan(Rate);
        Assert.True(Rms(settled) > 0.02, $"too quiet: {Rms(settled):0.0000}");
        Assert.All(settled.ToArray(), s => Assert.True(float.IsFinite(s) && Math.Abs(s) <= 1));

        double onHarmonic = Power(settled, 210);
        double offHarmonic = Power(settled, 157.5);
        Assert.True(onHarmonic > offHarmonic * 10, $"210 Hz {onHarmonic:0.0000}, 157.5 Hz {offHarmonic:0.0000}");
    }

    [Fact]
    public void Robot_is_silent_when_the_speaker_is()
    {
        var input = new float[Rate * 2 * 2];
        Tone(200, seconds: 1).CopyTo(input, 0);
        var output = ProcessInBlocks(new VoiceMasker(2, VoiceMaskStyle.Robot, enabled: true), input);
        Assert.True(Rms(output.AsSpan(Rate * 2 + Rate / 5 * 2)) < 0.002);
    }

    [Fact]
    public void Turning_it_on_fades_in_without_a_click_and_ends_fully_masked()
    {
        var input = Tone(300, seconds: 1);
        var masker = new VoiceMasker(2, VoiceMaskStyle.Deep);
        var output = new float[input.Length];
        int half = input.Length / 2;
        masker.Process(input.AsSpan(0, half), output.AsSpan(0, half));
        masker.Enabled = true;
        masker.Process(input.AsSpan(half), output.AsSpan(half));

        // No sample-to-sample jump bigger than the tone itself makes.
        double maxStep = 2 * Math.PI * 300 / Rate * 0.5 * 1.5;
        for (int i = 2; i < output.Length; i += 2)
        {
            Assert.True(Math.Abs(output[i] - output[i - 2]) < maxStep, $"jump of {Math.Abs(output[i] - output[i - 2]):0.000} at {i / 2}");
        }

        var end = output.AsSpan(output.Length - Rate / 4 * 2);
        Assert.True(Power(end, 300 * VoiceMasker.DeepRatio) > Power(end, 300) * 20,
            $"{Power(end, 300 * VoiceMasker.DeepRatio):0.000} / {Power(end, 300):0.000}");
    }

    [Fact]
    public void Changing_style_while_on_never_lets_the_real_voice_through()
    {
        var input = Tone(300, seconds: 1.5);
        var masker = new VoiceMasker(2, VoiceMaskStyle.Deep, enabled: true);
        var output = new float[input.Length];
        int third = input.Length / 3 / 2 * 2;
        masker.Process(input.AsSpan(0, third), output.AsSpan(0, third));
        masker.Style = VoiceMaskStyle.High;
        masker.Process(input.AsSpan(third), output.AsSpan(third));

        // Around the change: 25 ms windows never carry the original pitch.
        for (int at = third - Rate / 20 * 2; at < third + Rate / 10 * 2; at += Rate / 40 * 2)
        {
            var window = output.AsSpan(at, Rate / 40 * 2);
            Assert.True(Power(window, 300) < 0.05, $"original voice at {at / 2}: {Power(window, 300):0.000}");
        }
    }

    [Theory]
    [InlineData(VoiceMaskStyle.Deep)]
    [InlineData(VoiceMaskStyle.Robot)]
    public void A_masked_file_keeps_the_original_length_and_timing(VoiceMaskStyle style)
    {
        // Silence, then a tone from 1.0 s to 2.0 s, then silence.
        var input = new float[Rate * 3 * 2];
        Tone(250, seconds: 1).CopyTo(input, Rate * 2);
        var file = new MaskedFile(new ArraySource(input), style);

        var output = new List<float>();
        var block = new float[2 * 777];
        int n;
        while ((n = file.Read(block, 0, block.Length)) > 0) output.AddRange(block.AsSpan(0, n));

        Assert.Equal(input.Length, output.Count);
        var samples = output.ToArray();
        double before = Rms(samples.AsSpan(Rate * 2 * 9 / 10, Rate * 2 / 20)); // 0.90–0.95 s
        double inside = Rms(samples.AsSpan(Rate * 2 * 11 / 10, Rate * 2 / 20)); // 1.10–1.15 s
        double after = Rms(samples.AsSpan(Rate * 2 * 21 / 10, Rate * 2 / 20)); // 2.10–2.15 s
        Assert.True(before < 0.01 && after < 0.01, $"before {before:0.000}, after {after:0.000}");
        Assert.True(inside > 0.1, $"inside {inside:0.000}");
    }

    [Fact]
    public void The_engine_masks_each_microphone_with_its_own_style()
    {
        using var engine = new AudioEngine();
        var host = engine.AddMicrophone(new ConstantSource(0.25f), "Host");
        var guest = engine.AddMicrophone(new ConstantSource(0.25f), "Guest");
        Assert.Null(engine.MaskOf(host));
        Assert.Null(engine.MaskOf(guest));

        engine.SetMask(guest, VoiceMaskStyle.Robot);
        Assert.Null(engine.MaskOf(host));
        Assert.Equal(VoiceMaskStyle.Robot, engine.MaskOf(guest));
        var guestMasker = Assert.IsType<MaskedSource>(guest.Source).Masker;
        Assert.True(guestMasker.Enabled);
        Assert.Equal(VoiceMaskStyle.Robot, guestMasker.Style);

        // Another style on air, and a different one on the other microphone.
        engine.SetMask(guest, VoiceMaskStyle.High);
        engine.SetMask(host, VoiceMaskStyle.Deep);
        Assert.Equal(VoiceMaskStyle.High, engine.MaskOf(guest));
        Assert.Equal(VoiceMaskStyle.Deep, engine.MaskOf(host));

        engine.SetMask(guest, null);
        Assert.Null(engine.MaskOf(guest));
        Assert.False(guestMasker.Enabled);
        engine.RemoveMicrophone(guest);
        Assert.Null(engine.MaskOf(guest));
        engine.RemoveMicrophone(host);
    }

    private static float[] ProcessInBlocks(VoiceMasker masker, float[] input)
    {
        var output = new float[input.Length];
        for (int at = 0; at < input.Length;)
        {
            int count = Math.Min(2 * 441, input.Length - at);
            masker.Process(input.AsSpan(at, count), output.AsSpan(at, count));
            at += count;
        }

        return output;
    }

    private static float[] Tone(double hz, double seconds, float amplitude = 0.5f)
    {
        var samples = new float[(int)(Rate * seconds) * 2];
        for (int f = 0; f < samples.Length / 2; f++)
        {
            samples[2 * f] = samples[2 * f + 1] = amplitude * (float)Math.Sin(2 * Math.PI * hz * f / Rate);
        }

        return samples;
    }

    /// <summary>A buzzy, voice-like tone whose pitch glides.</summary>
    private static float[] Glide(double from, double to, double seconds)
    {
        int frames = (int)(Rate * seconds);
        var samples = new float[frames * 2];
        double phase = 0;
        for (int f = 0; f < frames; f++)
        {
            double hz = from + (to - from) * f / frames;
            phase += hz / Rate;
            double v = 0;
            for (int h = 1; h <= 12; h++) v += Math.Sin(2 * Math.PI * h * phase) / h;
            samples[2 * f] = samples[2 * f + 1] = (float)(0.25 * v);
        }

        return samples;
    }

    /// <summary>
    /// Amplitude of <paramref name="hz"/> in the left channel, averaged over 50 ms windows: the
    /// pitch shifter's grains do not keep one phase for longer than that.
    /// </summary>
    private static double Power(ReadOnlySpan<float> interleaved, double hz)
    {
        const int window = Rate / 20 * 2;
        if (interleaved.Length <= window) return Goertzel(interleaved, hz);
        double sum = 0;
        int count = 0;
        for (int at = 0; at + window <= interleaved.Length; at += window, count++) sum += Goertzel(interleaved.Slice(at, window), hz);
        return sum / count;
    }

    private static double Goertzel(ReadOnlySpan<float> interleaved, double hz)
    {
        int n = interleaved.Length / 2;
        double coefficient = 2 * Math.Cos(2 * Math.PI * hz / Rate);
        double s1 = 0, s2 = 0;
        for (int i = 0; i < n; i++)
        {
            double hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
            double s = interleaved[2 * i] * hann + coefficient * s1 - s2;
            s2 = s1;
            s1 = s;
        }

        return Math.Sqrt(Math.Max(0, s1 * s1 + s2 * s2 - coefficient * s1 * s2)) * 4 / n;
    }

    private static double Rms(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        foreach (var s in samples) sum += s * s;
        return samples.Length == 0 ? 0 : Math.Sqrt(sum / samples.Length);
    }

    private sealed class ArraySource(float[] samples) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat => AudioFormat.Mix;

        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, samples.Length - _position);
            samples.AsSpan(_position, n).CopyTo(buffer.AsSpan(offset));
            _position += n;
            return n;
        }
    }
}
