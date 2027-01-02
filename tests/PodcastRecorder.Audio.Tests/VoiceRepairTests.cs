using NAudio.Wave;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.Audio.Tests;

public class VoiceRepairTests
{
    [Fact]
    public void A_clean_recording_is_left_alone()
    {
        var plan = Analyze(Episode());

        Assert.False(plan.ChangesTone, plan.ToString());
        Assert.False(plan.NoisyBackground);
        Assert.False(plan.Clipped);
        Assert.False(plan.Narrowband);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(60)]
    public void Mains_hum_is_found_with_its_multiples(int mains)
    {
        var plan = Analyze(Episode().Mix(Hum(Seconds, mains, 0.003, 0.0015, 0.002)));

        Assert.Equal(mains, plan.HumHz);
        // The hum has its own notches; it is not a reason for the noise reduction.
        Assert.False(plan.NoisyBackground, plan.ToString());
        Assert.True(plan.HumHarmonics >= 3, plan.ToString());
    }

    [Fact]
    public void A_muffled_voice_gets_more_treble_but_a_telephone_one_does_not()
    {
        var muffled = Analyze(Episode(rollOffHz: 2000));
        Assert.True(muffled.BrightenDb >= 4, muffled.ToString());
        Assert.False(muffled.Narrowband);

        var phone = Analyze(Episode(cutOffHz: 3900));
        Assert.True(phone.Narrowband, phone.ToString());
        Assert.Equal(0, phone.BrightenDb);
    }

    [Fact]
    public void Boomy_lower_mids_are_turned_down()
    {
        var plan = Analyze(Episode(boostLowMids: 4));

        Assert.True(plan.MudCutDb < 0 && plan.MudCutDb >= -VoiceRepair.MaxMudCutDb, plan.ToString());
    }

    [Fact]
    public void Rumble_loud_noise_and_clipping_are_noticed()
    {
        var rumble = Analyze(Episode().Mix(Hum(Seconds, 25, 0.05)));
        Assert.True(rumble.RemoveRumble, rumble.ToString());
        var noisy = Analyze(Episode().Mix(Synth.Noise(Seconds, -40)));
        Assert.True(noisy.NoisyBackground, noisy.ToString());
        var clipped = Analyze(Episode(level: 8, clip: true));
        Assert.True(clipped.Clipped, clipped.ToString());
    }

    [Fact]
    public void Music_or_speech_without_pauses_is_not_taken_for_noise()
    {
        // Notes around the mains frequencies, each swelling and dying away, never a silence.
        var samples = new float[(long)(Seconds * AudioFormat.SampleRate) * 2];
        double[] notes = [49, 98, 123.5, 147, 196, 247];
        for (int f = 0; f < samples.Length / 2; f++)
        {
            double t = (double)f / AudioFormat.SampleRate, v = 0;
            for (int n = 0; n < notes.Length; n++)
            {
                double envelope = 0.15 + 0.85 * Math.Pow(Math.Sin(Math.PI * t * (0.7 + 0.13 * n)), 2);
                for (int h = 1; h <= 20; h++) v += 0.03 / h * envelope * Math.Sin(2 * Math.PI * notes[n] * h * t + n);
            }

            samples[f * 2] = samples[f * 2 + 1] = (float)v;
        }

        var plan = Analyze(new Synth(samples));

        Assert.False(plan.NoisyBackground, plan.ToString());
        Assert.Null(plan.HumHz);
        Assert.False(plan.RemoveRumble);
    }

    [Fact]
    public void The_notches_take_out_the_hum_and_leave_the_voice()
    {
        var plan = new RepairPlan { HumHz = 50, HumHarmonics = 3 };
        var stages = plan.PreStages();

        foreach (var hz in new[] { 50, 100, 150 })
        {
            Assert.True(Response(stages, hz) < -30, $"{hz} Hz: {Response(stages, hz):0.0} dB");
        }

        foreach (var hz in new[] { 80, 200, 1000, 4000 })
        {
            Assert.InRange(Response(stages, hz), -1, 0.1);
        }
    }

    [Fact]
    public void The_tone_corrections_have_the_gain_they_were_given()
    {
        var plan = new RepairPlan { BrightenDb = 6, MudCutDb = -4, RemoveRumble = true };

        Assert.Equal(6, Response(plan.PostStages(), 10000), 0);
        Assert.Equal(-4, Response(plan.PostStages(), VoiceRepair.MudHz), 0);
        Assert.InRange(Response(plan.PostStages(), 1200), -1, 1.5);
        Assert.True(Response(plan.PreStages(), 30) < -25);
        Assert.InRange(Response(plan.PreStages(), 150), -1, 0.1);
    }

    [Fact]
    public async Task The_automatic_edit_removes_hum_it_found()
    {
        var hummed = Episode().Mix(Hum(Seconds, 50, 0.01, 0.005));
        using var source = hummed.WriteTemp();
        using var output = new TempFile(".wav");
        var target = new RecordingTarget(output.Path, new WavEncoder(floatingPoint: true));

        var result = await EpisodeMaster.ExportAsync(source.Path, target, [],
            new MasterOptions { Repair = true, Normalize = false, Level = false });

        Assert.Equal(50, result.Repair?.HumHz);
        // In a pause, where only the hum and the room are left.
        var before = Goertzel(hummed.Samples, 50, PauseAt);
        var after = Goertzel(Read(output.Path), 50, PauseAt);
        Assert.True(after < before - 25, $"50 Hz was {before:0.0} dB, now {after:0.0} dB");
    }

    [Fact]
    public async Task Without_the_repair_the_result_says_nothing_about_it()
    {
        using var source = Episode().WriteTemp();
        using var output = new TempFile(".wav");
        var target = new RecordingTarget(output.Path, new WavEncoder(floatingPoint: true));

        var result = await EpisodeMaster.ExportAsync(source.Path, target, [], new MasterOptions());

        Assert.Null(result.Repair);
        Assert.False(result.NoiseReduced);
    }

    private const double Seconds = 24;

    /// <summary>Middle of the third pause of <see cref="Episode"/>.</summary>
    private static readonly double PauseAt = 3 * 2 + 2 + 0.5;

    private static RepairPlan Analyze(Synth audio)
    {
        using var file = audio.WriteTemp();
        return VoiceRepair.Analyze(file.Path);
    }

    /// <summary>
    /// A voice-like recording: 2 s of a 140 Hz voice with harmonics up to 8 kHz falling 6 dB an
    /// octave (about the long-term spectrum of speech), then 1 s of pause, over a quiet room.
    /// </summary>
    private static Synth Episode(double rollOffHz = 0, double cutOffHz = 0, double boostLowMids = 1, double level = 1, bool clip = false)
    {
        const double pitch = 140;
        int harmonics = (int)(8000 / pitch);
        var amplitudes = new double[harmonics + 1];
        for (int h = 1; h <= harmonics; h++)
        {
            double hz = h * pitch;
            double a = 1.0 / h;
            if (rollOffHz > 0) a /= Math.Sqrt(1 + Math.Pow(hz / rollOffHz, 6));
            if (cutOffHz > 0 && hz > cutOffHz) a = 0;
            if (hz is >= 150 and <= 500) a *= boostLowMids;
            amplitudes[h] = a;
        }

        var random = new Random(3);
        long frames = (long)(Seconds * AudioFormat.SampleRate);
        var samples = new float[frames * 2];
        double room = Math.Pow(10, -72 / 20.0) * Math.Sqrt(3);
        for (long f = 0; f < frames; f++)
        {
            double t = (double)f / AudioFormat.SampleRate;
            double v = 0;
            if (t % 3 < 2)
            {
                // Syllables: the voice swells and fades four times a second.
                double envelope = 0.5 - 0.5 * Math.Cos(2 * Math.PI * 4 * t);
                for (int h = 1; h <= harmonics; h++) v += amplitudes[h] * Math.Sin(2 * Math.PI * pitch * h * t + h);
                v *= 0.08 * level * envelope;
            }

            v += room * (random.NextDouble() * 2 - 1);
            if (clip) v = Math.Clamp(v, -1, 1);
            samples[f * 2] = samples[f * 2 + 1] = (float)v;
        }

        return new Synth(samples);
    }

    private static Synth Hum(double seconds, double hz, params double[] levels)
    {
        long frames = (long)(seconds * AudioFormat.SampleRate);
        var samples = new float[frames * 2];
        for (long f = 0; f < frames; f++)
        {
            double t = (double)f / AudioFormat.SampleRate, v = 0;
            for (int h = 0; h < levels.Length; h++) v += levels[h] * Math.Sin(2 * Math.PI * hz * (h + 1) * t);
            samples[f * 2] = samples[f * 2 + 1] = (float)v;
        }

        return new Synth(samples);
    }

    private static double Response(IReadOnlyList<BiquadCoefficients> stages, double hz) => stages.Sum(s => s.ResponseDb(hz));

    /// <summary>Level of one frequency over 0.4 s around <paramref name="seconds"/> (left channel), in dB.</summary>
    private static double Goertzel(float[] stereo, double hz, double seconds)
    {
        int n = (int)(0.4 * AudioFormat.SampleRate);
        long start = (long)((seconds - 0.2) * AudioFormat.SampleRate);
        double k = 2 * Math.Cos(2 * Math.PI * hz / AudioFormat.SampleRate), s1 = 0, s2 = 0;
        for (int i = 0; i < n; i++)
        {
            double s = stereo[(start + i) * 2] + k * s1 - s2;
            s2 = s1;
            s1 = s;
        }

        double power = s1 * s1 + s2 * s2 - k * s1 * s2;
        return 10 * Math.Log10(power / n / n + 1e-30);
    }

    private static float[] Read(string path)
    {
        using var reader = new WaveFileReader(path);
        var samples = new float[reader.SampleCount * reader.WaveFormat.Channels];
        int read = reader.ToSampleProvider().Read(samples, 0, samples.Length);
        return samples[..read];
    }
}
